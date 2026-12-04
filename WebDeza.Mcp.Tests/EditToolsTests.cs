using System.Text.Json;
using ModelContextProtocol;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Mcp.Tools;

namespace WebDeza.Mcp.Tests;

public sealed class EditToolsTests : IDisposable
{
    private readonly TestImageFolder _folder = new();
    private readonly ImagingCatalog _catalog = new();
    private readonly ImageStore _store;
    private readonly ImageTools _images;
    private readonly EditTools _tools;

    public EditToolsTests()
    {
        _store = new ImageStore(_catalog.Formats);
        _images = new ImageTools(_store, _catalog);
        _tools = new EditTools(_store, _catalog);
    }

    public void Dispose() => _folder.Dispose();

    /// <summary>Pattern の画像を PNG にして開き、ID を返す</summary>
    private async Task<string> OpenPattern(int width, int height)
    {
        string path = _folder.Write(_catalog, $"{Guid.NewGuid():N}.png", TestImageFolder.Pattern(width, height));
        return (await _images.OpenImage(path)).Id;
    }

    private Task<ImageBuffer> Current(string imageId)
        => _store.RunAsync(() => _store.Get(imageId).Current, null, CancellationToken.None);

    private Task<ImageInfo> Info(string imageId)
        => _store.RunAsync(() => ImageInfo.From(_store.Get(imageId)), null, CancellationToken.None);

    private static IReadOnlyDictionary<string, JsonElement> Params(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    private static ImageRegion Region(int x, int y, int width, int height)
        => new() { X = x, Y = y, Width = width, Height = height };

    /// <summary>画素 (x, y) の B・G・R・A</summary>
    private static (byte B, byte G, byte R, byte A) Pixel(ImageBuffer image, int x, int y)
    {
        int i = (y * image.Width + x) * 4;
        return (image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2], image.Pixels[i + 3]);
    }

    private string FilterName(string filterId) => _catalog.Filters.Find(filterId)!.DisplayName;

    // ---------------------------------------------------------------- S08 apply_filter

    [Fact]
    public async Task ApplyFilter_Region_ChangesOnlyInsideAndAddsOneStep()
    {
        string id = await OpenPattern(100, 80);
        var before = await Current(id);
        var region = new PixelRect(20, 10, 40, 30);

        var result = await _tools.ApplyFilter(id, MosaicFilterId, Params("""{"size": 8}"""), ImageRegion.From(region));

        var after = await Current(id);
        bool insideChanged = false;
        for (int y = 0; y < after.Height; y++)
        {
            for (int x = 0; x < after.Width; x++)
            {
                bool inside = x >= region.X && x < region.X + region.Width && y >= region.Y && y < region.Y + region.Height;
                if (inside) insideChanged |= Pixel(after, x, y) != Pixel(before, x, y);
                else Assert.Equal(Pixel(before, x, y), Pixel(after, x, y));
            }
        }
        Assert.True(insideChanged);

        Assert.Equal(1, result.Image.EditCount);
        Assert.Equal(FilterName(MosaicFilterId), result.Image.UndoName);
        Assert.True(result.Image.HasUnsavedEdits);
        Assert.Equal(MosaicFilterId, result.FilterId);
        Assert.Equal(8L, result.Parameters["size"]);
    }

    private const string MosaicFilterId = MosaicFilter.FilterId;

    [Fact]
    public async Task ApplyFilter_Blur_UndoNameIsFilterName()
    {
        string id = await OpenPattern(60, 40);

        var result = await _tools.ApplyFilter(id, BlurFilter.FilterId, Params("""{"radius": 3}"""));

        Assert.Equal("ぼかし", result.Image.UndoName);
        Assert.Equal(3.0, result.Parameters["radius"]);
    }

    [Fact]
    public async Task ApplyFilter_ValueOutOfRange_IsClampedAndReported()
    {
        string id = await OpenPattern(60, 40);

        var result = await _tools.ApplyFilter(id, BlurFilter.FilterId, Params("""{"radius": 500}"""));

        Assert.Equal(100.0, result.Parameters["radius"]);
        Assert.Equal(1, result.Image.EditCount);
    }

    [Fact]
    public async Task ApplyFilter_OmittedKeys_AreDefaultsInResult()
    {
        string id = await OpenPattern(60, 40);

        var result = await _tools.ApplyFilter(id, RasterFilter.FilterId, Params("""{"amplitude": 5}"""));

        var raster = _catalog.Filters.Find(RasterFilter.FilterId)!;
        Assert.Equal(raster.Parameters.Select(p => p.Key), result.Parameters.Keys);
        Assert.Equal(5L, result.Parameters["amplitude"]);
        Assert.Equal(100L, result.Parameters["period"]);
    }

    [Fact]
    public async Task ApplyFilter_WholeNumberAsDecimal_IsAcceptedForInteger()
    {
        string id = await OpenPattern(60, 40);

        var result = await _tools.ApplyFilter(id, MosaicFilterId, Params("""{"size": 4.0}"""));

        Assert.Equal(4L, result.Parameters["size"]);
    }

    [Fact]
    public async Task ApplyFilter_ParameterlessFilter_AddsOneStep()
    {
        string id = await OpenPattern(60, 40);

        var result = await _tools.ApplyFilter(id, InvertFilter.FilterId);

        Assert.Equal(1, result.Image.EditCount);
        Assert.Equal(FilterName(InvertFilter.FilterId), result.Image.UndoName);
        Assert.Empty(result.Parameters);
    }

    [Fact]
    public async Task ApplyFilter_DefaultValuesThatChangeNothing_AddNoStep()
    {
        // 既定値のぼかし（半径 0）は画像を変えないので、webDeza と同じく履歴に積まない
        string id = await OpenPattern(60, 40);

        var result = await _tools.ApplyFilter(id, BlurFilter.FilterId);

        Assert.Equal(0, result.Image.EditCount);
        Assert.False(result.Image.HasUnsavedEdits);
        Assert.Equal(0.0, result.Parameters["radius"]);
    }

    [Theory]
    [InlineData(BlurFilter.FilterId, """{"strength": 1}""", "strength")]          // 記述に無いキー
    [InlineData(BlurFilter.FilterId, """{"Radius": 1}""", "Radius")]              // キーは大文字小文字を区別する
    [InlineData(BlurFilter.FilterId, """{"radius": "abc"}""", "数値")]            // 種類に合わない値
    [InlineData(BlurFilter.FilterId, """{"radius": null}""", "数値")]
    [InlineData(MosaicFilter.FilterId, """{"size": 2.5}""", "整数")]              // 整数に小数
    [InlineData(MosaicFilter.FilterId, """{"size": "8"}""", "整数")]
    [InlineData(RasterFilter.FilterId, """{"margin": "xyz"}""", "次のどれか")]    // 選択肢に無い値
    [InlineData(RasterFilter.FilterId, """{"marginColor": "red"}""", "#RRGGBB")]  // 色として読めない値
    [InlineData(RasterFilter.FilterId, """{"marginColor": "#12345G"}""", "#RRGGBB")]
    [InlineData(BrickFilter.FilterId, """{"bevel": 1}""", "true か false")]       // bool に数値
    [InlineData(InvertFilter.FilterId, """{"amount": 1}""", "ありません")]        // パラメーターの無いフィルター
    public async Task ApplyFilter_InvalidParameters_AreErrorsAndImageIsUnchanged(string filterId, string json,
        string expected)
    {
        string id = await OpenPattern(60, 40);
        var before = await Current(id);

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.ApplyFilter(id, filterId, Params(json)));

        Assert.Contains(expected, ex.Message);
        Assert.Same(before, await Current(id));
        Assert.Equal(0, (await Info(id)).EditCount);
    }

    [Fact]
    public async Task ApplyFilter_ValidChoiceAndColor_AreAccepted()
    {
        string id = await OpenPattern(60, 40);
        var raster = _catalog.Filters.Find(RasterFilter.FilterId)!;
        string choice = raster.Parameters.Single(p => p.Key == "margin").Choices!.Last().Value;

        var result = await _tools.ApplyFilter(id, RasterFilter.FilterId,
            Params($$"""{"amplitude": 3, "margin": "{{choice}}", "marginColor": "#ff8000"}"""));

        Assert.Equal(choice, result.Parameters["margin"]);
        Assert.Equal("#FF8000", result.Parameters["marginColor"]);
    }

    [Fact]
    public async Task ApplyFilter_UnknownFilter_IsError()
    {
        string id = await OpenPattern(60, 40);

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.ApplyFilter(id, "no-such-filter"));

        Assert.Contains("no-such-filter", ex.Message);
        Assert.Equal(0, (await Info(id)).EditCount);
    }

    [Theory]
    [InlineData(50, 0, 20, 10)]
    [InlineData(0, 35, 10, 10)]
    [InlineData(0, 0, 0, 10)]
    [InlineData(-1, 0, 10, 10)]
    public async Task ApplyFilter_RegionOutsideImage_IsError(int x, int y, int width, int height)
    {
        string id = await OpenPattern(60, 40);

        await Assert.ThrowsAsync<McpException>(() =>
            _tools.ApplyFilter(id, InvertFilter.FilterId, region: Region(x, y, width, height)));

        Assert.Equal(0, (await Info(id)).EditCount);
    }

    [Fact]
    public async Task EditTools_UnknownImage_IsError()
    {
        await Assert.ThrowsAsync<McpException>(() => _tools.ApplyFilter("img9", InvertFilter.FilterId));
        await Assert.ThrowsAsync<McpException>(() => _tools.Crop("img9", Region(0, 0, 1, 1)));
        await Assert.ThrowsAsync<McpException>(() => _tools.Transform("img9", "rotate-right"));
        await Assert.ThrowsAsync<McpException>(() => _tools.Resize("img9", 10, 10));
        await Assert.ThrowsAsync<McpException>(() => _tools.Undo("img9"));
        await Assert.ThrowsAsync<McpException>(() => _tools.Redo("img9"));
    }

    // ---------------------------------------------------------------- S09 crop・transform・resize

    [Fact]
    public async Task Crop_Region_CutsToThatSize()
    {
        string id = await OpenPattern(400, 300);

        var info = await _tools.Crop(id, Region(10, 20, 300, 200));

        Assert.Equal(300, info.Width);
        Assert.Equal(200, info.Height);
        Assert.Equal(EditTools.CropEditName, info.UndoName);
        Assert.Equal(1, info.EditCount);
        var image = await Current(id);
        Assert.Equal((10, 20, 128, 255), Pixel(image, 0, 0));
    }

    [Fact]
    public async Task Crop_WholeImage_AddsNoStep()
    {
        string id = await OpenPattern(40, 30);

        var info = await _tools.Crop(id, Region(0, 0, 40, 30));

        Assert.Equal(0, info.EditCount);
    }

    [Theory]
    [InlineData(0, 0, 41, 30)]
    [InlineData(0, 0, 40, 0)]
    public async Task Crop_RegionOutsideImage_IsError(int x, int y, int width, int height)
    {
        string id = await OpenPattern(40, 30);

        await Assert.ThrowsAsync<McpException>(() => _tools.Crop(id, Region(x, y, width, height)));

        Assert.Equal(0, (await Info(id)).EditCount);
    }

    [Fact]
    public async Task Crop_WithoutRegion_IsError()
    {
        string id = await OpenPattern(40, 30);

        await Assert.ThrowsAsync<McpException>(() => _tools.Crop(id, null!));
    }

    [Theory]
    // 400×300 の画像。結果の左上 (0, 0) は、元の画像のどの画素か
    [InlineData("rotate-right", EditTools.RotateRightEditName, 300, 400, 0, 299)]
    [InlineData("rotate-left", EditTools.RotateLeftEditName, 300, 400, 399, 0)]
    [InlineData("flip-horizontal", EditTools.FlipHorizontalEditName, 400, 300, 399, 0)]
    [InlineData("flip-vertical", EditTools.FlipVerticalEditName, 400, 300, 0, 299)]
    public async Task Transform_RotatesOrFlips(string operation, string name, int width, int height, int sourceX,
        int sourceY)
    {
        string id = await OpenPattern(400, 300);

        var info = await _tools.Transform(id, operation);

        Assert.Equal(width, info.Width);
        Assert.Equal(height, info.Height);
        Assert.Equal(name, info.UndoName);
        var image = await Current(id);
        Assert.Equal(((byte)(sourceX % 256), (byte)(sourceY % 256), (byte)128, (byte)255), Pixel(image, 0, 0));
    }

    [Theory]
    [InlineData("rotate")]
    [InlineData("Rotate-Right")]
    [InlineData("")]
    public async Task Transform_UnknownOperation_IsError(string operation)
    {
        string id = await OpenPattern(40, 30);

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.Transform(id, operation));

        Assert.Contains("rotate-right", ex.Message);
        Assert.Equal(0, (await Info(id)).EditCount);
    }

    [Fact]
    public async Task Resize_ChangesSizeWithoutKeepingAspect()
    {
        string id = await OpenPattern(400, 300);

        var info = await _tools.Resize(id, 150, 100);

        Assert.Equal(150, info.Width);
        Assert.Equal(100, info.Height);
        Assert.Equal(EditTools.ResizeEditName, info.UndoName);
    }

    [Fact]
    public async Task Resize_SameSize_AddsNoStep()
    {
        string id = await OpenPattern(40, 30);

        var info = await _tools.Resize(id, 40, 30);

        Assert.Equal(0, info.EditCount);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-5, 100)]
    [InlineData(30001, 100)]
    [InlineData(100, 30001)]
    [InlineData(30000, 30000)] // 幅 × 高さ × 4 が配列の上限を超える
    public async Task Resize_OutOfRange_IsError(int width, int height)
    {
        string id = await OpenPattern(40, 30);

        await Assert.ThrowsAsync<McpException>(() => _tools.Resize(id, width, height));

        Assert.Equal(0, (await Info(id)).EditCount);
    }

    // ---------------------------------------------------------------- S10 undo・redo

    [Fact]
    public async Task UndoRedo_ReturnsToEachState()
    {
        string id = await OpenPattern(60, 40);
        var opened = (byte[])(await Current(id)).Pixels.Clone();

        await _tools.ApplyFilter(id, InvertFilter.FilterId);
        var first = (byte[])(await Current(id)).Pixels.Clone();
        await _tools.Transform(id, "rotate-right");

        var undone1 = await _tools.Undo(id);
        Assert.Equal(60, undone1.Width);
        Assert.Equal(FilterName(InvertFilter.FilterId), undone1.UndoName);
        Assert.Equal(EditTools.RotateRightEditName, undone1.RedoName);
        Assert.True(undone1.HasUnsavedEdits);

        var undone2 = await _tools.Undo(id);
        Assert.Equal(opened, (await Current(id)).Pixels);
        Assert.Equal(0, undone2.EditCount);
        Assert.Null(undone2.UndoName);
        Assert.False(undone2.HasUnsavedEdits); // 開いた時の状態に戻った

        var redone = await _tools.Redo(id);
        Assert.Equal(first, (await Current(id)).Pixels);
        Assert.Equal(1, redone.EditCount);
        Assert.True(redone.HasUnsavedEdits);
    }

    [Fact]
    public async Task Undo_WithoutHistory_IsError()
    {
        string id = await OpenPattern(40, 30);

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.Undo(id));

        Assert.Equal("元に戻せる編集がありません。", ex.Message);
    }

    [Fact]
    public async Task Redo_WithoutUndoneEdit_IsError()
    {
        string id = await OpenPattern(40, 30);
        await _tools.ApplyFilter(id, InvertFilter.FilterId);

        var ex = await Assert.ThrowsAsync<McpException>(() => _tools.Redo(id));

        Assert.Equal("やり直せる編集がありません。", ex.Message);
    }

    [Fact]
    public async Task NewEditAfterUndo_ClearsRedo()
    {
        string id = await OpenPattern(40, 30);
        await _tools.ApplyFilter(id, InvertFilter.FilterId);
        await _tools.Undo(id);

        var info = await _tools.Transform(id, "flip-vertical");

        Assert.Null(info.RedoName);
        await Assert.ThrowsAsync<McpException>(() => _tools.Redo(id));
    }

    [Fact]
    public async Task Edits_AreSeparatePerImage()
    {
        string a = await OpenPattern(40, 30);
        string b = await OpenPattern(40, 30);

        await _tools.Transform(a, "rotate-right");

        Assert.Equal(1, (await Info(a)).EditCount);
        Assert.Equal(0, (await Info(b)).EditCount);
        await Assert.ThrowsAsync<McpException>(() => _tools.Undo(b));
    }
}
