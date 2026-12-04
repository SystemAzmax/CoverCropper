using System.Text.Json;
using ModelContextProtocol;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Mcp.Tools;

namespace WebDeza.Mcp.Tests;

public sealed class SaveToolsTests : IDisposable
{
    /// <summary>ファイル名に入る日時を決めた TimeProvider（ローカル時刻 = UTC）</summary>
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 8, 7, TimeSpan.Zero);

    private readonly TestImageFolder _folder = new();
    private readonly ImagingCatalog _catalog = new();
    private readonly ImageStore _store;
    private readonly ImageTools _images;
    private readonly EditTools _edits;
    private readonly SaveTools _tools;
    private readonly string _outputFolder;

    public SaveToolsTests()
    {
        _store = new ImageStore(_catalog.Formats);
        _images = new ImageTools(_store, _catalog);
        _edits = new EditTools(_store, _catalog);
        _tools = new SaveTools(_store, _catalog, new FixedTime(Now));
        _outputFolder = Path.Combine(_folder.Path, "out");
        Directory.CreateDirectory(_outputFolder);
    }

    public void Dispose() => _folder.Dispose();

    private async Task<(string Id, string Path)> Open(ImageBuffer image, string fileName = "photo.png")
    {
        string path = _folder.Write(_catalog, fileName, image);
        return ((await _images.OpenImage(path)).Id, path);
    }

    /// <summary>JPEG にすると大きくなる画像（乱数の画素。乱数の種は決めてある）</summary>
    private static ImageBuffer Noise(int width, int height)
    {
        var random = new Random(1234);
        var pixels = new byte[ImageBuffer.GetByteLength(width, height)];
        random.NextBytes(pixels);
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        return ImageBuffer.Create(width, height, pixels, isOpaque: true);
    }

    private static IReadOnlyDictionary<string, JsonElement> Options(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    private string OutPath(string fileName) => Path.Combine(_outputFolder, fileName);

    private ImageBuffer Decode(string path) => _catalog.Formats.Decode(path).Image;

    // ---------------------------------------------------------------- S11 estimate_size・save_image

    [Theory]
    [InlineData("jpeg", """{"quality": 70}""", ".jpg")]
    [InlineData("png", null, ".png")]
    [InlineData("bmp", null, ".bmp")]
    public async Task EstimateSize_MatchesSavedFileSizeExactly(string format, string? options, string extension)
    {
        var (id, _) = await Open(Noise(120, 80));
        var values = options is null ? null : Options(options);

        var estimate = await _tools.EstimateSize(id, format, values);
        var saved = await _tools.SaveImage(id, outputPath: OutPath("result" + extension), format: format, options: values);

        Assert.Equal(estimate.Bytes, saved.Bytes);
        Assert.Equal(estimate.Bytes, new FileInfo(saved.Path).Length);
        Assert.Equal(estimate.Options, saved.Options);
        Assert.Equal(format, estimate.Format);
        Assert.True(estimate.FitsSizeLimit);
    }

    [Fact]
    public async Task SaveImage_JpegWithSizeLimit_FitsAndReportsQuality()
    {
        var (id, _) = await Open(Noise(300, 300));
        const long limit = 30 * 1024;

        var unlimited = await _tools.EstimateSize(id, "jpeg");
        Assert.True(unlimited.Bytes > limit); // 上限が効く画像であることを確かめておく

        var estimate = await _tools.EstimateSize(id, "jpeg", maxBytes: limit);
        var saved = await _tools.SaveImage(id, outputPath: OutPath("limited.jpg"), maxBytes: limit);

        Assert.True(saved.FitsSizeLimit);
        Assert.True(new FileInfo(saved.Path).Length <= limit);
        long quality = Assert.IsType<long>(saved.Options["quality"]);
        Assert.InRange(quality, 1, 84);
        Assert.Equal(estimate.Bytes, saved.Bytes);
        Assert.Equal(estimate.Options["quality"], quality);
    }

    [Fact]
    public async Task SaveImage_LimitThatCannotBeMet_SavesWithLowestQuality()
    {
        var (id, _) = await Open(Noise(300, 300));

        var saved = await _tools.SaveImage(id, outputPath: OutPath("tiny.jpg"), maxBytes: 100);

        Assert.False(saved.FitsSizeLimit);
        Assert.Equal(1L, saved.Options["quality"]);
        Assert.True(File.Exists(saved.Path));
    }

    [Fact]
    public async Task SizeLimit_OnFormatWithoutSizeTuning_IsError()
    {
        var (id, _) = await Open(Noise(40, 30));

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.EstimateSize(id, "png", maxBytes: 30 * 1024));
        Assert.Contains("maxBytes", ex.Message);

        await Assert.ThrowsAsync<McpException>(() =>
            _tools.SaveImage(id, outputPath: OutPath("a.png"), maxBytes: 30 * 1024));
        Assert.False(File.Exists(OutPath("a.png")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task SizeLimit_LessThanOne_IsError(long maxBytes)
    {
        var (id, _) = await Open(Noise(40, 30));

        await Assert.ThrowsAsync<McpException>(() => _tools.EstimateSize(id, "jpeg", maxBytes: maxBytes));
    }

    [Fact]
    public async Task Options_OutOfRange_AreClampedAndOmittedAreDefaults()
    {
        var (id, _) = await Open(Noise(40, 30));

        var jpeg = await _tools.EstimateSize(id, "jpeg", Options("""{"quality": 500}"""));
        var png = await _tools.EstimateSize(id, "png");

        Assert.Equal(100L, jpeg.Options["quality"]);
        Assert.Equal(false, png.Options["interlace"]);
    }

    [Theory]
    [InlineData("jpeg", """{"quality": "high"}""")]
    [InlineData("jpeg", """{"quality": 80.5}""")]
    [InlineData("jpeg", """{"progressive": true}""")]
    [InlineData("tiff", """{"compression": "jpeg"}""")]
    [InlineData("png", """{"interlace": "yes"}""")]
    public async Task Options_Invalid_AreErrors(string format, string options)
    {
        var (id, _) = await Open(Noise(40, 30));

        await Assert.ThrowsAsync<McpException>(() => _tools.EstimateSize(id, format, Options(options)));
    }

    [Theory]
    [InlineData("no-such-format", "ありません")]
    [InlineData("gif", "保存できません")]
    public async Task Format_UnknownOrNotSavable_IsError(string format, string expected)
    {
        var (id, _) = await Open(Noise(40, 30));

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.EstimateSize(id, format));

        Assert.Contains(expected, ex.Message);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#FFF")]
    [InlineData("FF0000")]
    [InlineData("#GG0000")]
    public async Task Background_Invalid_IsError(string background)
    {
        var (id, _) = await Open(TestImageFolder.Pattern(40, 30, transparentLeft: true));

        await Assert.ThrowsAsync<McpException>(() => _tools.EstimateSize(id, "jpeg", background: background));
    }

    [Fact]
    public async Task EstimateSize_DoesNotWriteAnythingOrChangeState()
    {
        var (id, _) = await Open(Noise(40, 30));
        await _edits.ApplyFilter(id, InvertFilter.FilterId);

        await _tools.EstimateSize(id, "jpeg");

        Assert.Empty(Directory.GetFileSystemEntries(_outputFolder));
        Assert.True((await _images.ListImages()).Single().HasUnsavedEdits);
    }

    // ---------------------------------------------------------------- S12 save_image

    [Fact]
    public async Task SaveImage_ExistingFile_IsErrorAndFileIsUnchanged()
    {
        var (id, _) = await Open(Noise(40, 30));
        string existing = OutPath("existing.jpg");
        File.WriteAllText(existing, "前からあるファイル");

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(id, outputPath: existing));

        Assert.Contains("既にあります", ex.Message);
        Assert.Equal("前からあるファイル", File.ReadAllText(existing));
    }

    [Fact]
    public async Task SaveImage_SourceOfAnOpenImage_IsError()
    {
        var (first, firstPath) = await Open(Noise(40, 30), "first.png");
        var (_, secondPath) = await Open(Noise(20, 10), "second.png");
        byte[] before = File.ReadAllBytes(secondPath);

        // 自分の元ファイルにも、ほかに開いている画像の元ファイルにも書かない（大文字小文字は区別しない）
        await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(first, outputPath: firstPath));
        var ex = await Assert.ThrowsAsync<McpException>(() =>
            _tools.SaveImage(first, outputPath: secondPath.ToUpperInvariant()));

        Assert.Contains("元ファイル", ex.Message);
        Assert.Equal(before, File.ReadAllBytes(secondPath));
    }

    [Fact]
    public async Task SaveImage_OutputFolder_UsesSourceNameAndTime()
    {
        var (id, _) = await Open(Noise(40, 30), "photo.png");

        var first = await _tools.SaveImage(id, outputFolder: _outputFolder, format: "jpeg");
        var second = await _tools.SaveImage(id, outputFolder: _outputFolder, format: "jpeg");

        Assert.Equal(OutPath("photo_20261204_090807.jpg"), first.Path);
        Assert.Equal(OutPath("photo_20261204_090807_2.jpg"), second.Path);
        Assert.True(File.Exists(first.Path));
        Assert.True(File.Exists(second.Path));
    }

    [Fact]
    public async Task SaveImage_OutputFolderWithoutFormat_IsError()
    {
        var (id, _) = await Open(Noise(40, 30));

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(id, outputFolder: _outputFolder));

        Assert.Contains("format", ex.Message);
    }

    [Theory]
    [InlineData("result.png", "jpeg")]
    [InlineData("result.jpg", "png")]
    [InlineData("result", "png")]
    public async Task SaveImage_ExtensionThatDoesNotMatchFormat_IsError(string fileName, string format)
    {
        var (id, _) = await Open(Noise(40, 30));

        var ex = await Assert.ThrowsAsync<McpException>(() =>
            _tools.SaveImage(id, outputPath: OutPath(fileName), format: format));

        Assert.Contains("拡張子", ex.Message);
        Assert.False(File.Exists(OutPath(fileName)));
    }

    [Theory]
    [InlineData("result.jpeg", "jpeg")]
    [InlineData("result.JPG", "jpeg")]
    [InlineData("result.tif", "tiff")]
    public async Task SaveImage_FormatFromExtension(string fileName, string expectedFormat)
    {
        var (id, _) = await Open(Noise(40, 30));

        var saved = await _tools.SaveImage(id, outputPath: OutPath(fileName));

        Assert.Equal(expectedFormat, saved.Format);
        Assert.Equal(expectedFormat, _catalog.Formats.FindByExtension(Path.GetExtension(saved.Path))!.Id);
    }

    [Theory]
    [InlineData("result.gif")]   // 読めるだけの形式
    [InlineData("result.xyz")]   // 登録されていない拡張子
    [InlineData("result")]
    public async Task SaveImage_ExtensionWithoutSavableFormat_IsError(string fileName)
    {
        var (id, _) = await Open(Noise(40, 30));

        await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(id, outputPath: OutPath(fileName)));
    }

    [Fact]
    public async Task SaveImage_TransparentToJpeg_PaintsBackground()
    {
        var (id, _) = await Open(TestImageFolder.Pattern(80, 40, transparentLeft: true));

        var saved = await _tools.SaveImage(id, outputPath: OutPath("red.jpg"), background: "#FF0000");

        var image = Decode(saved.Path);
        int i = (20 * image.Width + 10) * 4; // 透過していた左半分の内側
        Assert.InRange(image.Pixels[i + 2], 230, 255); // R
        Assert.InRange(image.Pixels[i + 1], 0, 25);    // G
        Assert.InRange(image.Pixels[i], 0, 25);        // B
    }

    [Fact]
    public async Task SaveImage_TransparentToPng_KeepsTransparency()
    {
        var (id, _) = await Open(TestImageFolder.Pattern(80, 40, transparentLeft: true));

        var saved = await _tools.SaveImage(id, outputPath: OutPath("alpha.png"), background: "#FF0000");

        var image = Decode(saved.Path);
        Assert.Equal(0, image.Pixels[3]);
        Assert.False(image.IsOpaque);
    }

    [Fact]
    public async Task SaveImage_ClearsUnsavedEditsUntilNextEdit()
    {
        var (id, _) = await Open(Noise(40, 30));
        await _edits.Transform(id, "rotate-right");

        var saved = await _tools.SaveImage(id, outputPath: OutPath("rotated.png"));

        Assert.False(saved.Image.HasUnsavedEdits);
        Assert.Equal(30, Decode(saved.Path).Width); // 編集した今の画像を保存した
        Assert.False((await _images.ListImages()).Single().HasUnsavedEdits);

        var edited = await _edits.ApplyFilter(id, InvertFilter.FilterId);
        Assert.True(edited.Image.HasUnsavedEdits);

        // 保存した時点に戻れば、保存していない編集は無い
        var undone = await _edits.Undo(id);
        Assert.False(undone.HasUnsavedEdits);
    }

    [Fact]
    public async Task SaveImage_DoesNotChangeTheSourceFile()
    {
        var (id, path) = await Open(Noise(40, 30));
        byte[] before = File.ReadAllBytes(path);
        await _edits.ApplyFilter(id, InvertFilter.FilterId);

        await _tools.SaveImage(id, outputPath: OutPath("inverted.png"));
        await _tools.SaveImage(id, outputFolder: _folder.Path, format: "png"); // 元ファイルと同じフォルダ

        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task SaveImage_PathArguments_AreChecked()
    {
        var (id, _) = await Open(Noise(40, 30));

        // どちらか一方だけ
        await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(id));
        await Assert.ThrowsAsync<McpException>(() =>
            _tools.SaveImage(id, outputPath: OutPath("a.png"), outputFolder: _outputFolder));

        // 絶対パスだけ
        var relative = await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(id, outputPath: "a.png"));
        Assert.Contains("絶対パス", relative.Message);
        await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(id, outputFolder: "out", format: "png"));

        // 無いフォルダ
        string missing = Path.Combine(_folder.Path, "missing");
        var noFolder = await Assert.ThrowsAsync<McpException>(() =>
            _tools.SaveImage(id, outputPath: Path.Combine(missing, "a.png")));
        Assert.Contains("フォルダがありません", noFolder.Message);
        await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage(id, outputFolder: missing, format: "png"));
        Assert.False(Directory.Exists(missing));

        // 無い画像
        await Assert.ThrowsAsync<McpException>(() => _tools.SaveImage("img9", outputPath: OutPath("b.png")));
        await Assert.ThrowsAsync<McpException>(() => _tools.EstimateSize("img9", "png"));

        Assert.Empty(Directory.GetFileSystemEntries(_outputFolder));
    }
}
