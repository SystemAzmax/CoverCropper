using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using WebDeza.Imaging;
using WebDeza.Mcp.Tools;

namespace WebDeza.Mcp.Tests;

public sealed class ImageToolsTests : IDisposable
{
    private readonly TestImageFolder _folder = new();
    private readonly ImagingCatalog _catalog = new();
    private readonly ImageStore _store;
    private readonly ImageTools _tools;

    public ImageToolsTests()
    {
        _store = new ImageStore(_catalog.Formats);
        _tools = new ImageTools(_store, _catalog);
    }

    public void Dispose() => _folder.Dispose();

    private string WritePattern(string fileName, int width, int height, bool transparentLeft = false)
        => _folder.Write(_catalog, fileName, TestImageFolder.Pattern(width, height, transparentLeft));

    // ---------------------------------------------------------------- S05 open_image

    [Fact]
    public async Task OpenImage_SupportedFile_ReturnsInfo()
    {
        string path = WritePattern("photo.png", 120, 80, transparentLeft: true);

        var info = await _tools.OpenImage(path);

        Assert.Equal("img1", info.Id);
        Assert.Equal(path, info.Path);
        Assert.Equal(120, info.Width);
        Assert.Equal(80, info.Height);
        Assert.Equal("png", info.SourceFormat);
        Assert.True(info.HasTransparency);
        Assert.Equal(0, info.EditCount);
        Assert.Null(info.UndoName);
        Assert.Null(info.RedoName);
        Assert.False(info.HasUnsavedEdits);
    }

    [Fact]
    public async Task OpenImage_Jpeg_IsOpaqueAndReportsSourceFormat()
    {
        string path = _folder.Write(_catalog, "photo.jpg", TestImageFolder.Pattern(64, 48), "jpeg");

        var info = await _tools.OpenImage(path);

        Assert.Equal("jpeg", info.SourceFormat);
        Assert.False(info.HasTransparency);
    }

    [Fact]
    public async Task OpenImage_PathWithDots_IsStoredAsFullPath()
    {
        string path = WritePattern("photo.png", 10, 10);
        string dotted = Path.Combine(_folder.Path, "sub", "..", "photo.png");

        var info = await _tools.OpenImage(dotted);

        Assert.Equal(path, info.Path);
    }

    [Theory]
    [InlineData("photo.png")]
    [InlineData(@"images\photo.png")]
    [InlineData(@"\photo.png")]
    [InlineData("")]
    public async Task OpenImage_RelativePath_IsError(string path)
    {
        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.OpenImage(path));
        Assert.Contains("絶対パス", ex.Message);
    }

    [Fact]
    public async Task OpenImage_MissingFile_IsError()
    {
        string path = Path.Combine(_folder.Path, "missing.png");

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.OpenImage(path));

        Assert.StartsWith("画像を読み込めませんでした。", ex.Message);
        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public async Task OpenImage_UnsupportedExtension_IsM01()
    {
        string path = _folder.WriteText("notes.txt", "これは画像ではない");

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.OpenImage(path));

        Assert.Equal("対応していないファイル形式です。", ex.Message);
    }

    [Fact]
    public async Task OpenImage_ContentThatIsNotAnImage_IsError()
    {
        // 拡張子は対応していても、中身が読めない
        string path = _folder.WriteText("broken.png", "これは画像ではない");

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.OpenImage(path));

        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
        Assert.Empty(await _tools.ListImages());
    }

    [Fact]
    public async Task OpenImage_51st_IsError()
    {
        string path = WritePattern("photo.png", 8, 8);
        for (int i = 0; i < ImageStore.MaxImages; i++) await _tools.OpenImage(path);

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.OpenImage(path));

        Assert.Contains("50 枚", ex.Message);
        Assert.Equal(ImageStore.MaxImages, (await _tools.ListImages()).Count);
    }

    [Fact]
    public async Task OpenImage_DoesNotHoldTheFile()
    {
        // 読み終えたらすぐ閉じるので、開いた後に元ファイルを消せる
        string path = WritePattern("photo.png", 30, 20);
        await _tools.OpenImage(path);

        File.Delete(path);

        Assert.False(File.Exists(path));
        Assert.Single(await _tools.ListImages());
    }

    // ---------------------------------------------------------------- S06 view_image

    private static (byte[] Png, ViewInfo Info) ReadView(CallToolResult result)
    {
        Assert.NotEqual(true, result.IsError);
        var image = Assert.IsType<ImageContentBlock>(result.Content[0]);
        Assert.Equal("image/png", image.MimeType);
        var text = Assert.IsType<TextContentBlock>(result.Content[1]);
        var info = JsonSerializer.Deserialize<ViewInfo>(text.Text, McpJson.Options)!;
        return (image.DecodedData.ToArray(), info);
    }

    private ImageBuffer DecodePng(byte[] png)
    {
        using var stream = new MemoryStream(png);
        return _catalog.Formats.FindById("png")!.Decoder!.Decode(stream, CancellationToken.None).Image;
    }

    [Fact]
    public async Task ViewImage_LargeImage_ShrinksLongSideToMaxSize()
    {
        string path = WritePattern("large.png", 3000, 2000);
        var opened = await _tools.OpenImage(path);

        var (png, info) = ReadView(await _tools.ViewImage(opened.Id, maxSize: 1000));

        var decoded = DecodePng(png);
        Assert.Equal(1000, decoded.Width);
        Assert.Equal(667, decoded.Height);
        Assert.Equal(opened.Id, info.ImageId);
        Assert.Equal(1000, info.Width);
        Assert.Equal(667, info.Height);
        Assert.Equal(1.0 / 3, info.Scale, 10);
        Assert.Equal(ImageRegion.From(new PixelRect(0, 0, 3000, 2000)), info.Region);
    }

    [Fact]
    public async Task ViewImage_SmallImage_IsNotEnlarged()
    {
        string path = WritePattern("small.png", 100, 50);
        var opened = await _tools.OpenImage(path);

        var (png, info) = ReadView(await _tools.ViewImage(opened.Id, maxSize: 1000));

        var decoded = DecodePng(png);
        Assert.Equal(100, decoded.Width);
        Assert.Equal(50, decoded.Height);
        Assert.Equal(1.0, info.Scale);
        // 縮めていないので、画素はそのまま
        Assert.Equal(TestImageFolder.Pattern(100, 50).Pixels, decoded.Pixels);
    }

    [Fact]
    public async Task ViewImage_Region_ReturnsThatRegion()
    {
        string path = WritePattern("photo.png", 400, 300);
        var opened = await _tools.OpenImage(path);
        var region = new ImageRegion { X = 10, Y = 20, Width = 300, Height = 200 };

        var (png, info) = ReadView(await _tools.ViewImage(opened.Id, region: region));

        var decoded = DecodePng(png);
        Assert.Equal(300, decoded.Width);
        Assert.Equal(200, decoded.Height);
        Assert.Equal(region, info.Region);
        Assert.Equal(1.0, info.Scale);
        // 左上の画素は、画像の (10, 20)
        Assert.Equal(10, decoded.Pixels[0]);
        Assert.Equal(20, decoded.Pixels[1]);
    }

    [Fact]
    public async Task ViewImage_DefaultMaxSize_Is1024()
    {
        string path = WritePattern("wide.png", 2048, 100);
        var opened = await _tools.OpenImage(path);

        var (_, info) = ReadView(await _tools.ViewImage(opened.Id));

        Assert.Equal(1024, info.Width);
        Assert.Equal(50, info.Height);
        Assert.Equal(0.5, info.Scale);
    }

    [Fact]
    public async Task ViewImage_KeepsTransparency()
    {
        string path = WritePattern("alpha.png", 20, 10, transparentLeft: true);
        var opened = await _tools.OpenImage(path);

        var (png, _) = ReadView(await _tools.ViewImage(opened.Id));

        var decoded = DecodePng(png);
        Assert.Equal(0, decoded.Pixels[3]);
        Assert.Equal(255, decoded.Pixels[(20 - 1) * 4 + 3]);
    }

    [Theory]
    [InlineData(63)]
    [InlineData(2049)]
    [InlineData(0)]
    public async Task ViewImage_MaxSizeOutOfRange_IsError(int maxSize)
    {
        string path = WritePattern("photo.png", 100, 50);
        var opened = await _tools.OpenImage(path);

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.ViewImage(opened.Id, maxSize));

        Assert.Contains("64〜2048", ex.Message);
    }

    [Theory]
    [InlineData(-1, 0, 10, 10)]
    [InlineData(0, -1, 10, 10)]
    [InlineData(91, 0, 10, 10)]
    [InlineData(0, 41, 10, 10)]
    [InlineData(0, 0, 0, 10)]
    [InlineData(0, 0, 10, -5)]
    [InlineData(int.MaxValue, 0, int.MaxValue, 10)]
    public async Task ViewImage_RegionOutsideImage_IsError(int x, int y, int width, int height)
    {
        string path = WritePattern("photo.png", 100, 50);
        var opened = await _tools.OpenImage(path);
        var region = new ImageRegion { X = x, Y = y, Width = width, Height = height };

        await Assert.ThrowsAsync<McpException>(() => _tools.ViewImage(opened.Id, region: region));
    }

    [Fact]
    public async Task ViewImage_UnknownId_IsError()
    {
        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.ViewImage("img9"));
        Assert.Contains("img9", ex.Message);
    }

    [Theory]
    [InlineData(3000, 2000, 1000, 1000, 667)]
    [InlineData(2000, 3000, 1000, 667, 1000)]
    [InlineData(1000, 1000, 64, 64, 64)]
    [InlineData(5000, 1, 64, 64, 1)]
    [InlineData(1024, 768, 1024, 1024, 768)]
    public void FitWithin_ShrinksOnlyWhenLongSideIsOver(int width, int height, int maxSize, int expectedWidth,
        int expectedHeight)
    {
        var (w, h, _) = ImageTools.FitWithin(width, height, maxSize);

        Assert.Equal(expectedWidth, w);
        Assert.Equal(expectedHeight, h);
    }

    // ---------------------------------------------------------------- S07 list_images・close_image

    [Fact]
    public async Task CloseImage_RemovesItFromListAndIdsAreNotReused()
    {
        string first = WritePattern("first.png", 10, 10);
        string second = WritePattern("second.png", 20, 10);
        var a = await _tools.OpenImage(first);
        var b = await _tools.OpenImage(second);

        await _tools.CloseImage(a.Id);

        var listed = Assert.Single(await _tools.ListImages());
        Assert.Equal(b, listed);

        // 閉じた ID・無い ID はエラー
        await Assert.ThrowsAsync<McpException>(() => _tools.CloseImage(a.Id));
        await Assert.ThrowsAsync<McpException>(() => _tools.ViewImage(a.Id));
        await Assert.ThrowsAsync<McpException>(() => _tools.CloseImage("img99"));

        // ID は使い回さない
        var c = await _tools.OpenImage(first);
        Assert.Equal("img3", c.Id);
    }

    [Fact]
    public async Task ListImages_ReturnsOpenOrder()
    {
        string first = WritePattern("b.png", 10, 10);
        string second = WritePattern("a.png", 20, 10);
        await _tools.OpenImage(first);
        await _tools.OpenImage(second);
        await _tools.OpenImage(first); // 同じファイルを開き直すと、別の ID の画像になる

        var listed = await _tools.ListImages();

        Assert.Equal(new[] { "img1", "img2", "img3" }, listed.Select(i => i.Id));
        Assert.Equal(new[] { first, second, first }, listed.Select(i => i.Path));
    }

    [Fact]
    public async Task ListImages_NothingOpen_IsEmpty()
    {
        Assert.Empty(await _tools.ListImages());
    }

    // ---------------------------------------------------------------- ImageStore

    [Fact]
    public void Store_UsedOutsideRunAsync_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => _store.All);
        Assert.Throws<InvalidOperationException>(() => _store.Get("img1"));
    }

    [Fact]
    public async Task Store_OtherExceptions_BecomeToolErrorsWithTheirMessage()
    {
        // SDK は McpException 以外の例外の文を返さないので、日本語の文の McpException にする
        var ex = await Assert.ThrowsAsync<McpException>(() => _store.RunAsync<int>(
            () => throw new InvalidOperationException("壊れています"), d => $"失敗しました。（{d}）", CancellationToken.None));
        Assert.Equal("失敗しました。（壊れています）", ex.Message);

        var oom = await Assert.ThrowsAsync<McpException>(() => _store.RunAsync<int>(
            () => throw new OutOfMemoryException(), null, CancellationToken.None));
        Assert.Equal(ImageStore.OutOfMemoryDetail, oom.Message);
    }

    [Fact]
    public async Task Store_RunsOneOperationAtATime()
    {
        int running = 0, maxRunning = 0;
        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => _store.RunAsync(() =>
        {
            int now = Interlocked.Increment(ref running);
            maxRunning = Math.Max(maxRunning, now);
            Thread.Sleep(20);
            Interlocked.Decrement(ref running);
            return true;
        }, null, CancellationToken.None)));

        await Task.WhenAll(tasks);

        Assert.Equal(1, maxRunning);
    }
}
