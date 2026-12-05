using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace WebDeza.Mcp.Tests;

/// <summary>ビルドした webDeza.Mcp.exe を子プロセスとして起動し、MCP クライアントとして標準入出力でやり取りする</summary>
public class StdioServerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private static string ServerPath()
    {
        // テストのプロジェクトが参照しているので、テストの出力フォルダに exe が置かれる
        string path = Path.Combine(AppContext.BaseDirectory, "webDeza.Mcp.exe");
        Assert.True(File.Exists(path), $"MCP サーバーの exe がありません: {path}");
        return path;
    }

    private static Task<McpClient> ConnectAsync(CancellationToken cancellationToken)
        => McpClient.CreateAsync(
            new StdioClientTransport(new StdioClientTransportOptions { Name = "webDeza", Command = ServerPath() }),
            cancellationToken: cancellationToken);

    [Fact]
    public async Task Server_AnswersOverStdio_WithNameToolsAndUnescapedJson()
    {
        // S04: 標準出力が MCP の通信だけになっていて（ログが混ざると、クライアントが読めずに失敗する）、
        // サーバーの名前・ツールの一覧・ツールの結果が返る
        using var cts = new CancellationTokenSource(Timeout);
        await using var client = await ConnectAsync(cts.Token);

        Assert.Equal(McpServerInfo.Name, client.ServerInfo?.Name);

        var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
        Assert.Contains(tools, t => t.Name == "list_formats");
        Assert.Contains(tools, t => t.Name == "list_filters");
        Assert.All(tools.Where(t => t.Name.StartsWith("list_", StringComparison.Ordinal)),
            t => Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint));

        var result = await client.CallToolAsync("list_formats", cancellationToken: cts.Token);
        Assert.NotEqual(true, result.IsError);
        string text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

        // 日本語はエスケープせずに返す（AI が読みやすいように）。名前は Windows の表示言語のもの（実装計画書 21-4）
        Assert.Contains(TestCulture.BySystemLanguage("品質", "Quality"), text);
        using var json = JsonDocument.Parse(text);
        var ids = json.RootElement.EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
        Assert.Equal("jpeg", ids[0]);
        Assert.Contains("png", ids);

        // 画像のツールも並び、ツールのエラーは日本語の文で返る（SDK の決まった英語の文にならない）
        Assert.Contains(tools, t => t.Name == "open_image");
        Assert.Contains(tools, t => t.Name == "view_image");
        var error = await client.CallToolAsync("open_image",
            new Dictionary<string, object?> { ["path"] = "photo.png" }, cancellationToken: cts.Token);
        Assert.True(error.IsError);
        // 文は理由だけ（SDK の英語の前置きが付かない）
        Assert.StartsWith("パスは絶対パスで指定してください",
            Assert.IsType<TextContentBlock>(Assert.Single(error.Content)).Text);

        // view_image の PNG が、MCP の画像として届く
        using var folder = new TestImageFolder();
        string path = folder.Write(new ImagingCatalog(), "photo.png", TestImageFolder.Pattern(300, 200));
        var opened = await client.CallToolAsync("open_image",
            new Dictionary<string, object?> { ["path"] = path }, cancellationToken: cts.Token);
        Assert.NotEqual(true, opened.IsError);
        var view = await client.CallToolAsync("view_image",
            new Dictionary<string, object?> { ["imageId"] = "img1", ["maxSize"] = 100 }, cancellationToken: cts.Token);
        Assert.NotEqual(true, view.IsError);
        var image = Assert.IsType<ImageContentBlock>(view.Content[0]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, image.DecodedData.ToArray()[..4]);
        using var viewJson = JsonDocument.Parse(Assert.IsType<TextContentBlock>(view.Content[1]).Text);
        Assert.Equal(100, viewJson.RootElement.GetProperty("width").GetInt32());
        Assert.Equal(67, viewJson.RootElement.GetProperty("height").GetInt32());

        // 編集のツールは読み取り専用ではない。パラメーター（キー → 値）と範囲が、JSON の引数から読める
        Assert.All(tools.Where(t => t.Name is "apply_filter" or "crop" or "transform" or "resize" or "undo" or "redo"),
            t => Assert.NotEqual(true, t.ProtocolTool.Annotations?.ReadOnlyHint));
        Assert.Equal(6, tools.Count(t => t.Name is "apply_filter" or "crop" or "transform" or "resize" or "undo" or "redo"));
        var filtered = await client.CallToolAsync("apply_filter", new Dictionary<string, object?>
        {
            ["imageId"] = "img1",
            ["filterId"] = "blur",
            ["parameters"] = new Dictionary<string, object?> { ["radius"] = 500 },
            ["region"] = new Dictionary<string, object?> { ["x"] = 10, ["y"] = 20, ["width"] = 100, ["height"] = 50 },
        }, cancellationToken: cts.Token);
        Assert.NotEqual(true, filtered.IsError);
        using var filteredJson = JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(filtered.Content)).Text);
        Assert.Equal(100, filteredJson.RootElement.GetProperty("parameters").GetProperty("radius").GetDouble());
        Assert.Equal(TestCulture.BySystemLanguage("ぼかし", "Blur"), filteredJson.RootElement.GetProperty("image").GetProperty("undoName").GetString());

        var badKey = await client.CallToolAsync("apply_filter", new Dictionary<string, object?>
        {
            ["imageId"] = "img1",
            ["filterId"] = "blur",
            ["parameters"] = new Dictionary<string, object?> { ["strength"] = 1 },
        }, cancellationToken: cts.Token);
        Assert.True(badKey.IsError);
        Assert.StartsWith($"フィルター「{TestCulture.BySystemLanguage("ぼかし", "Blur")}」に、パラメーター「strength」はありません。",
            Assert.IsType<TextContentBlock>(Assert.Single(badKey.Content)).Text);

        // estimate_size は読み取り専用、save_image は違う。同じ引数なら、計算したサイズと保存したファイルのサイズが一致する
        Assert.True(tools.Single(t => t.Name == "estimate_size").ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.NotEqual(true, tools.Single(t => t.Name == "save_image").ProtocolTool.Annotations?.ReadOnlyHint);
        var saveArguments = new Dictionary<string, object?>
        {
            ["imageId"] = "img1",
            ["format"] = "jpeg",
            ["options"] = new Dictionary<string, object?> { ["quality"] = 60 },
        };
        var estimate = await client.CallToolAsync("estimate_size", saveArguments, cancellationToken: cts.Token);
        Assert.NotEqual(true, estimate.IsError);
        using var estimateJson = JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(estimate.Content)).Text);

        saveArguments["outputFolder"] = folder.Path;
        var saved = await client.CallToolAsync("save_image", saveArguments, cancellationToken: cts.Token);
        Assert.NotEqual(true, saved.IsError);
        using var savedJson = JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(saved.Content)).Text);
        string savedPath = savedJson.RootElement.GetProperty("path").GetString()!;
        Assert.StartsWith(Path.Combine(folder.Path, "photo_"), savedPath);
        Assert.Equal(estimateJson.RootElement.GetProperty("bytes").GetInt64(), new FileInfo(savedPath).Length);
        Assert.Equal(60, savedJson.RootElement.GetProperty("options").GetProperty("quality").GetInt64());
        Assert.False(savedJson.RootElement.GetProperty("image").GetProperty("hasUnsavedEdits").GetBoolean());
    }
}
