using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>エッジ抽出とエンボス（設計書 F-06、E48・E49）</summary>
public class EdgeEmbossFilterTests
{
    private static ImageBuffer Apply(IImageFilter filter, ImageBuffer image)
        => filter.Apply(image, ParameterValues.Empty, FilterContext.ForExport());

    /// <summary>左半分が left、右半分が right の灰色（不透明）</summary>
    private static ImageBuffer Halves(int width, int height, byte left, byte right)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                byte v = x < width / 2 ? left : right;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (v, v, v, 255);
            }
        return ImageBuffer.Create(width, height, pixels);
    }

    private static byte Red(ImageBuffer image, int x, int y) => image.Pixels[(y * image.Width + x) * 4 + 2];

    /// <summary>Y（グレイスケールと同じく四捨五入した値）。範囲の外は端の画素を延ばす</summary>
    private static int Luma(ImageBuffer image, int x, int y)
    {
        x = Math.Clamp(x, 0, image.Width - 1);
        y = Math.Clamp(y, 0, image.Height - 1);
        int i = (y * image.Width + x) * 4;
        decimal luma = 0.299m * image.Pixels[i + 2] + 0.587m * image.Pixels[i + 1] + 0.114m * image.Pixels[i];
        return (int)Math.Round(luma, MidpointRounding.AwayFromZero);
    }

    /// <summary>R・G・B が同じ値で、アルファが元の画像と同じか</summary>
    private static void AssertGrayKeepingAlpha(ImageBuffer source, ImageBuffer result)
    {
        for (int i = 0; i < source.Pixels.Length; i += 4)
        {
            Assert.Equal(result.Pixels[i + 2], result.Pixels[i]);
            Assert.Equal(result.Pixels[i + 2], result.Pixels[i + 1]);
            Assert.Equal(source.Pixels[i + 3], result.Pixels[i + 3]);
        }
    }

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptors_MatchDesign()
    {
        var edges = new EdgeDetectFilter();
        var emboss = new EmbossFilter();

        Assert.Equal(("edges", "エッジ抽出"), (edges.Id, edges.DisplayName));
        Assert.Equal(("emboss", "エンボス"), (emboss.Id, emboss.DisplayName));
        // パラメーターは無く（メニューからすぐにかける）、IsIdentity は常に false
        Assert.Empty(edges.Parameters);
        Assert.Empty(emboss.Parameters);
        Assert.False(edges.IsIdentity(ParameterValues.Empty));
        Assert.False(emboss.IsIdentity(ParameterValues.Empty));
    }

    // ---------------------------------------------------------------- E48

    [Theory]
    [InlineData(0xFF336699u)]
    [InlineData(0x80C86432u)]
    public void Edges_SolidColor_AllZero(uint bgra)
    {
        var image = PasteTests.Solid(12, 8, bgra);

        var result = Apply(new EdgeDetectFilter(), image);

        AssertGrayKeepingAlpha(image, result);
        Assert.All(Enumerable.Range(0, 12 * 8), i => Assert.Equal(0, result.Pixels[i * 4]));
    }

    [Fact]
    public void Edges_VerticalBoundary_Is255_FarIsZero()
    {
        // 左が黒・右が白（x = 10 から）。境目の両側の画素は Gx = 4 × 255 で 255
        var result = Apply(new EdgeDetectFilter(), Halves(20, 6, 0, 255));

        for (int y = 0; y < 6; y++)
            for (int x = 0; x < 20; x++)
                Assert.Equal(x is 9 or 10 ? 255 : 0, Red(result, x, y));
    }

    [Fact]
    public void Edges_ThenInvert_BlackLinesOnWhite()
    {
        var edges = Apply(new EdgeDetectFilter(), Halves(20, 6, 0, 255));

        var result = Apply(new InvertFilter(), edges);

        for (int x = 0; x < 20; x++) Assert.Equal(x is 9 or 10 ? 0 : 255, Red(result, x, 3));
    }

    [Fact]
    public void Edges_MatchesFormulaForEveryPixel()
    {
        var image = TestBuffers.Distinct(30, 20);

        var result = Apply(new EdgeDetectFilter(), image);

        AssertGrayKeepingAlpha(image, result);
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 30; x++)
            {
                int L(int dx, int dy) => Luma(image, x + dx, y + dy);
                int gx = L(1, -1) + 2 * L(1, 0) + L(1, 1) - L(-1, -1) - 2 * L(-1, 0) - L(-1, 1);
                int gy = L(-1, 1) + 2 * L(0, 1) + L(1, 1) - L(-1, -1) - 2 * L(0, -1) - L(1, -1);
                double expected = Math.Min(255, Math.Round(Math.Sqrt(gx * gx + gy * gy) / 4, MidpointRounding.AwayFromZero));
                Assert.Equal((byte)expected, Red(result, x, y));
            }
    }

    // ---------------------------------------------------------------- E49

    [Theory]
    [InlineData(0xFF336699u)]
    [InlineData(0x80C86432u)]
    public void Emboss_SolidColor_All128(uint bgra)
    {
        var image = PasteTests.Solid(12, 8, bgra);

        var result = Apply(new EmbossFilter(), image);

        AssertGrayKeepingAlpha(image, result);
        Assert.All(Enumerable.Range(0, 12 * 8), i => Assert.Equal(128, result.Pixels[i * 4]));
    }

    [Fact]
    public void Emboss_VerticalBoundary_MovesAwayFrom128_FarIs128()
    {
        // 左が黒・右が白: 境目の両側は右下の重み（−1）で暗くなる。左が白・右が黒なら明るくなる
        var dark = Apply(new EmbossFilter(), Halves(20, 6, 0, 255));
        var bright = Apply(new EmbossFilter(), Halves(20, 6, 255, 0));

        for (int x = 0; x < 20; x++)
        {
            Assert.Equal(x is 9 or 10 ? 0 : 128, Red(dark, x, 3));
            Assert.Equal(x is 9 or 10 ? 255 : 128, Red(bright, x, 3));
        }
    }

    [Fact]
    public void Emboss_MatchesFormulaForEveryPixel()
    {
        var image = TestBuffers.Distinct(30, 20);

        var result = Apply(new EmbossFilter(), image);

        AssertGrayKeepingAlpha(image, result);
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 30; x++)
            {
                int L(int dx, int dy) => Luma(image, x + dx, y + dy);
                int value = L(-1, -1) + L(0, -1) + L(-1, 0) - L(1, 0) - L(0, 1) - L(1, 1) + 128;
                Assert.Equal((byte)Math.Clamp(value, 0, 255), Red(result, x, y));
            }
    }

    // ---------------------------------------------------------------- 共通

    [Theory]
    [InlineData(typeof(EdgeDetectFilter), 0)]
    [InlineData(typeof(EmbossFilter), 128)]
    public void OnePixelImage_Works(Type type, byte expected)
    {
        var filter = (IImageFilter)Activator.CreateInstance(type)!;

        var result = Apply(filter, ImageBuffer.Create(1, 1, [10, 200, 30, 255]));

        Assert.Equal(new byte[] { expected, expected, expected, 255 }, result.Pixels);
    }

    [Theory]
    [InlineData(typeof(EdgeDetectFilter))]
    [InlineData(typeof(EmbossFilter))]
    public void Opacity_AndInput_DoNotChange(Type type)
    {
        var filter = (IImageFilter)Activator.CreateInstance(type)!;
        var image = TestBuffers.Distinct(30, 20); // 半透明を含む
        var before = image.Pixels.ToArray();

        Assert.False(Apply(filter, image).IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(filter, TestBuffers.DistinctOpaque(5, 5)).IsOpaque);
    }

    [Theory]
    [InlineData(typeof(EdgeDetectFilter))]
    [InlineData(typeof(EmbossFilter))]
    public void Canceled_Throws(Type type)
    {
        var filter = (IImageFilter)Activator.CreateInstance(type)!;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            filter.Apply(TestBuffers.Distinct(8, 8), ParameterValues.Empty, new FilterContext(1, cts.Token)));
    }
}
