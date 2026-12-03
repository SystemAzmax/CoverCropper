using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>グレイスケールとセピア調（設計書 F-06、E42・E43）</summary>
public class GrayscaleSepiaFilterTests
{
    private static ImageBuffer Apply(IImageFilter filter, ImageBuffer image)
        => filter.Apply(image, ParameterValues.Empty, FilterContext.ForExport());

    /// <summary>1 画素の画像（R・G・B・A で指定）</summary>
    private static ImageBuffer Pixel(byte r, byte g, byte b, byte a = 255)
        => ImageBuffer.Create(1, 1, [b, g, r, a]);

    private static (byte R, byte G, byte B, byte A) Rgba(ImageBuffer image, int index = 0)
    {
        int i = index * 4;
        return (image.Pixels[i + 2], image.Pixels[i + 1], image.Pixels[i], image.Pixels[i + 3]);
    }

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptors_MatchDesign()
    {
        var grayscale = new GrayscaleFilter();
        var sepia = new SepiaFilter();

        Assert.Equal(("grayscale", "グレイスケール"), (grayscale.Id, grayscale.DisplayName));
        Assert.Equal(("sepia", "セピア調"), (sepia.Id, sepia.DisplayName));
        // パラメーターは無く（メニューからすぐにかける）、IsIdentity は常に false
        Assert.Empty(grayscale.Parameters);
        Assert.Empty(sepia.Parameters);
        Assert.False(grayscale.IsIdentity(ParameterValues.Empty));
        Assert.False(sepia.IsIdentity(ParameterValues.Empty));
    }

    // ---------------------------------------------------------------- E42

    [Theory]
    [InlineData(255, 0, 0, 76)]      // 0.299 × 255 = 76.245
    [InlineData(0, 255, 0, 150)]     // 0.587 × 255 = 149.685
    [InlineData(0, 0, 255, 29)]      // 0.114 × 255 = 29.07
    [InlineData(200, 100, 50, 124)]  // 59.8 + 58.7 + 5.7 = 124.2
    [InlineData(255, 255, 255, 255)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(0, 0, 250, 29)]      // 0.114 × 250 = 28.5 → 0 から遠い方へ 29
    public void Grayscale_ColorPixel_BecomesRoundedLuma(byte r, byte g, byte b, byte expected)
    {
        var result = Rgba(Apply(new GrayscaleFilter(), Pixel(r, g, b)));

        Assert.Equal((expected, expected, expected, (byte)255), result);
    }

    [Fact]
    public void Grayscale_MatchesFormulaForEveryPixel()
    {
        var image = TestBuffers.Distinct(40, 30);

        var result = Apply(new GrayscaleFilter(), image);

        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            decimal y = 0.299m * image.Pixels[i + 2] + 0.587m * image.Pixels[i + 1] + 0.114m * image.Pixels[i];
            Assert.Equal((byte)Math.Round(y, MidpointRounding.AwayFromZero), result.Pixels[i]);
        }
    }

    [Fact]
    public void Grayscale_KeepsAlpha_AndOpacity()
    {
        var image = TestBuffers.Distinct(30, 20); // 半透明を含む

        var result = Apply(new GrayscaleFilter(), image);

        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            Assert.Equal(image.Pixels[i + 3], result.Pixels[i + 3]);
            Assert.Equal(result.Pixels[i], result.Pixels[i + 1]);
            Assert.Equal(result.Pixels[i], result.Pixels[i + 2]);
        }
        Assert.False(result.IsOpaque);
        Assert.True(Apply(new GrayscaleFilter(), TestBuffers.DistinctOpaque(5, 5)).IsOpaque);
    }

    [Fact]
    public void Grayscale_IsIdempotent_AndDoesNotChangeInput()
    {
        var image = TestBuffers.Distinct(30, 20);
        var before = image.Pixels.ToArray();

        var once = Apply(new GrayscaleFilter(), image);
        var twice = Apply(new GrayscaleFilter(), once);

        TestBuffers.AssertSameImage(once, twice); // 灰色の Y は、その灰色のまま
        Assert.Equal(before, image.Pixels);
    }

    // ---------------------------------------------------------------- E43

    [Theory]
    [InlineData(255, 255, 255, 255, 230, 179)]  // 白はクリーム色（白飛びしない）
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(128, 128, 128, 128, 115, 90)]   // 115.2 → 115、89.6 → 90
    public void Sepia_Gray_BecomesSepiaTone(byte r, byte g, byte b, byte er, byte eg, byte eb)
    {
        var result = Rgba(Apply(new SepiaFilter(), Pixel(r, g, b)));

        Assert.Equal((er, eg, eb, (byte)255), result);
    }

    [Fact]
    public void Sepia_UsesUnroundedLuma()
    {
        // (R, G, B) = (0, 0, 5): Y = 0.57。丸めた Y（1）からではなく、0.57 から計算する
        // R = 0.57 → 1、G = 0.513 → 1、B = 0.399 → 0（丸めた Y からだと B = 0.7 → 1）
        var result = Rgba(Apply(new SepiaFilter(), Pixel(0, 0, 5)));

        Assert.Equal(((byte)1, (byte)1, (byte)0, (byte)255), result);
    }

    [Fact]
    public void Sepia_KeepsAlpha_AndMatchesFormulaForEveryPixel()
    {
        var image = TestBuffers.Distinct(40, 30);

        var result = Apply(new SepiaFilter(), image);

        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            decimal y = 0.299m * image.Pixels[i + 2] + 0.587m * image.Pixels[i + 1] + 0.114m * image.Pixels[i];
            Assert.Equal((byte)Math.Round(y, MidpointRounding.AwayFromZero), result.Pixels[i + 2]);
            Assert.Equal((byte)Math.Round(0.9m * y, MidpointRounding.AwayFromZero), result.Pixels[i + 1]);
            Assert.Equal((byte)Math.Round(0.7m * y, MidpointRounding.AwayFromZero), result.Pixels[i]);
            Assert.Equal(image.Pixels[i + 3], result.Pixels[i + 3]);
        }
        Assert.False(result.IsOpaque);
    }

    [Theory]
    [InlineData(typeof(GrayscaleFilter))]
    [InlineData(typeof(SepiaFilter))]
    public void Canceled_Throws(Type type)
    {
        var filter = (IImageFilter)Activator.CreateInstance(type)!;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            filter.Apply(TestBuffers.Distinct(8, 8), ParameterValues.Empty, new FilterContext(1, cts.Token)));
    }
}
