using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>CG原画調変換（設計書 F-06、E53）</summary>
public class LineArtFilterTests
{
    private readonly LineArtFilter _filter = new();

    private static ImageBuffer Apply(IImageFilter filter, ImageBuffer image)
        => filter.Apply(image, ParameterValues.Empty, FilterContext.ForExport());

    private static byte Red(ImageBuffer image, int x, int y) => image.Pixels[(y * image.Width + x) * 4 + 2];

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("line-art", "CG原画調変換"), (_filter.Id, _filter.DisplayName));
        // パラメーターは無く（メニューからすぐにかける）、IsIdentity は常に false
        Assert.Empty(_filter.Parameters);
        Assert.False(_filter.IsIdentity(ParameterValues.Empty));
    }

    // ---------------------------------------------------------------- E53

    [Theory]
    [InlineData(0xFF336699u)]
    [InlineData(0x80C86432u)]
    public void SolidColor_AllWhite_KeepingAlpha(uint bgra)
    {
        var image = PasteTests.Solid(12, 8, bgra);

        var result = Apply(_filter, image);

        for (int i = 0; i < image.Pixels.Length; i += 4)
            Assert.Equal(new byte[] { 255, 255, 255, image.Pixels[i + 3] }, result.Pixels.AsSpan(i, 4).ToArray());
    }

    [Fact]
    public void DarkLineOnWhite_BothSidesBecomeBlack_FarStaysWhite()
    {
        // 白い地（12×6）の x = 5 に黒い 1 px の縦線。エッジ抽出では線の両隣が 255（線の上は左右が同じなので 0）、反転して黒と白
        var image = PasteTests.Solid(12, 6, 0xFFFFFFFFu);
        for (int y = 0; y < 6; y++) image.Pixels.AsSpan((y * 12 + 5) * 4, 3).Clear();

        var result = Apply(_filter, image);

        for (int y = 0; y < 6; y++)
            for (int x = 0; x < 12; x++)
                Assert.Equal(x is 4 or 6 ? 0 : 255, Red(result, x, y));
    }

    [Fact]
    public void SameAsEdgeDetectThenInvert()
    {
        var image = TestBuffers.Distinct(30, 20); // 半透明を含む

        var expected = Apply(new InvertFilter(), Apply(new EdgeDetectFilter(), image));

        TestBuffers.AssertSameImage(expected, Apply(_filter, image));
    }

    [Fact]
    public void Opacity_AndInput_DoNotChange()
    {
        var image = TestBuffers.Distinct(30, 20);
        var before = image.Pixels.ToArray();

        Assert.False(Apply(_filter, image).IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(_filter, TestBuffers.DistinctOpaque(5, 5)).IsOpaque);
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), ParameterValues.Empty, new FilterContext(1, cts.Token)));
    }
}
