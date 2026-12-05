# WebDeza.Mcp.Tests（MCP サーバーの単体テスト）のコード説明

MCP サーバー（WebDeza.Mcp）のツールのテスト。ほとんどはツールのクラスを直接 `new` して呼び、1 件だけはビルドした exe を子プロセスとして起動して、本物の MCP クライアントとしてやり取りする。

| 項目 | 内容 |
|---|---|
| 種類 | xUnit のテスト（`net10.0-windows`） |
| 参照 | WebDeza.Mcp（exe もテストの出力フォルダにコピーされる） |
| 実行 | `dotnet test WebDeza.Mcp.Tests` |
| 関連する設計書 | webDeza 設計書 6.6（S01〜S12） |

## 1. ファイル

| ファイル | 対象 | テスト数の目安 |
|---|---|---|
| `CatalogToolsTests.cs` | `list_formats`・`list_filters` | 3 |
| `ImageToolsTests.cs` | `open_image`・`list_images`・`view_image`・`close_image` | 24 |
| `EditToolsTests.cs` | `apply_filter`・`crop`・`transform`・`resize`・`undo`・`redo` | 26 |
| `SaveToolsTests.cs` | `estimate_size`・`save_image` | 22 |
| `StdioServerTests.cs` | exe を起動しての通信（S04） | 1 |
| `TestImageFolder.cs` | 補助: 一時フォルダと、位置が画素の値で分かるテスト画像 | |
| `TestCulture.cs` | 補助: `ModuleInitializer` で、テストの表示言語を `ja-JP` に固定する。固定する前の Windows の表示言語を `SystemUICulture` に覚えておき、exe を起動するテスト（`StdioServerTests`）は、MCP サーバーが返す名前（ぼかし / Blur など）をそれで決める（`BySystemLanguage`） | |

テストの中のコメント `S05` などは、設計書 6.6 のテスト番号。

## 2. ツールを直接呼ぶテスト

```csharp
public sealed class ImageToolsTests : IDisposable
{
    private readonly TestImageFolder _folder = new();
    private readonly ImagingCatalog _catalog = new();   // 本物の形式とフィルター
    private readonly ImageStore _store;
    private readonly ImageTools _tools;

    public ImageToolsTests()
    {
        _store = new ImageStore(_catalog.Formats);
        _tools = new ImageTools(_store, _catalog);
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task OpenImage_SupportedFile_ReturnsInfo()
    {
        string path = _folder.Write(_catalog, "photo.png", TestImageFolder.Pattern(120, 80, transparentLeft: true));
        var info = await _tools.OpenImage(path);
        Assert.Equal("img1", info.Id);
    }
}
```

- ツールのクラスは DI の primary constructor なので、テストでは手で組み立てる。DI コンテナーもサーバーも要らない。
- エラーのテストは `await Assert.ThrowsAsync<McpException>(...)` で文を確かめる。
- `TestImageFolder.Pattern(w, h)` は B = x mod 256、G = y mod 256 の画像。切り抜きや回転の後の画素から、元の位置が分かる。
- xUnit はテストクラスのインスタンスをテストごとに作るので、コンストラクターで準備・`Dispose` で後片付けをする。

## 3. exe を起動するテスト（StdioServerTests）

- テストのプロジェクトが WebDeza.Mcp を参照しているので、`webDeza.Mcp.exe` がテストの出力フォルダに置かれる。それを `StdioClientTransport` で起動し、SDK の `McpClient` でつなぐ。
- 確かめること: 標準出力に MCP の通信以外が混ざらない（混ざるとつながらない）、サーバー名、ツールの一覧と annotations、結果の JSON の日本語がエスケープされていない、エラーが日本語の文だけで返る。
- タイムアウトは 60 秒（`CancellationTokenSource`）。

「SDK のクライアントで自分のサーバーを起動して確かめる」書き方は、ほかの MCP サーバーを作るときにも使える。
