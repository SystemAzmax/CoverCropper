using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

public class MosaicFilterTests
{
    private readonly MosaicFilter _filter = new();

    private static ParameterValues Size(int size) => ParameterValues.Empty.With(MosaicFilter.SizeKey, size);

    private ImageBuffer Mosaic(ImageBuffer image, int size, double pixelScale = 1)
        => _filter.Apply(image, Size(size), new FilterContext(pixelScale, CancellationToken.None));

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal("mosaic", _filter.Id);
        Assert.Equal("モザイク", _filter.DisplayName);
        var size = Assert.Single(_filter.Parameters);
        Assert.Equal((MosaicFilter.SizeKey, "ブロックの大きさ", ParameterKind.Integer, 1.0, 200.0, 1.0, "px"),
            (size.Key, size.DisplayName, size.Kind, size.Min, size.Max, size.Step, size.Unit));
        Assert.Equal(1L, Convert.ToInt64(size.Default));
    }

    // ---------------------------------------------------------------- E40

    [Fact]
    public void SizeOne_IsIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Size(1)));
        Assert.True(_filter.IsIdentity(Size(-5))); // 範囲外は 1 に丸める
        Assert.False(_filter.IsIdentity(Size(2)));

        var image = TestBuffers.Distinct(8, 6);
        Assert.Same(image, Mosaic(image, 1));
    }

    [Theory]
    [InlineData(0xFF336699u)]   // 不透明
    [InlineData(0x80C86432u)]   // 半透明
    [InlineData(0x00000000u)]   // 透明
    public void SolidColor_DoesNotChange(uint bgra)
    {
        var image = PasteTests.Solid(30, 20, bgra);

        var result = Mosaic(image, 7);

        TestBuffers.AssertSameImage(image, result);
        Assert.Equal(image.IsOpaque, result.IsOpaque);
    }

    [Theory]
    [InlineData(4, 4, 2)]   // 割り切れる: 2×2 のブロックごとに、中の 4 画素の平均
    [InlineData(5, 5, 2)]   // 右端・下端の半端なブロックは、その中の画素だけの平均
    [InlineData(7, 3, 4)]   // 横も縦も半端
    [InlineData(3, 2, 10)]  // ブロックが画像より大きい: 全体が 1 色
    public void Blocks_AreFilledWithAverageOfTheirPixels(int width, int height, int size)
    {
        var image = TestBuffers.DistinctOpaque(width, height);

        var result = Mosaic(image, size);

        Assert.Equal((width, height), (result.Width, result.Height));
        Assert.True(result.IsOpaque);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int bx = x / size * size, by = y / size * size;
            var expected = Average(image, bx, by, Math.Min(bx + size, width), Math.Min(by + size, height));
            Assert.Equal(expected, TestBuffers.PixelAt(result, x, y));
        }
    }

    [Fact]
    public void TransparentPixel_DoesNotDarkenColor_AndAlphaIsAveraged()
    {
        // 左上が透明な黒 (0,0,0,0)、ほかが不透明な白の 2×2 を大きさ 2 で
        var image = PasteTests.Solid(2, 2, 0xFFFFFFFFu);
        Array.Clear(image.Pixels, 0, 4);
        image = ImageBuffer.Create(2, 2, image.Pixels);

        var result = Mosaic(image, 2);

        // 色は白のまま（灰色にならない）で、アルファは 765 ÷ 4 = 191.25 → 191
        for (int y = 0; y < 2; y++)
        for (int x = 0; x < 2; x++)
            Assert.Equal(0xBFFFFFFFu, TestBuffers.PixelAt(result, x, y));
        Assert.False(result.IsOpaque);
    }

    [Fact]
    public void FullyTransparentBlock_BecomesTransparentBlack()
    {
        var pixels = new byte[4 * 2 * 4];
        for (int i = 0; i < pixels.Length; i += 4) pixels[i + 2] = 200; // 赤だが透明
        var image = ImageBuffer.Create(4, 2, pixels);

        var result = Mosaic(image, 2);

        Assert.All(result.Pixels, p => Assert.Equal(0, p));
    }

    [Fact]
    public void SemiTransparentPixels_AreAveragedWithPremultipliedAlpha()
    {
        // 赤 (アルファ 255) と青 (アルファ 85) の 2×1。色 = Σ(色 × アルファ) ÷ Σアルファ、アルファ = Σアルファ ÷ 2
        var pixels = new byte[] { 0, 0, 255, 255, 255, 0, 0, 85 };
        var image = ImageBuffer.Create(2, 1, pixels);

        var result = Mosaic(image, 2);

        // 赤 = 255 × 255 ÷ 340 = 191.25 → 191、青 = 255 × 85 ÷ 340 = 63.75 → 64、アルファ = 170
        Assert.Equal(new byte[] { 64, 0, 191, 170, 64, 0, 191, 170 }, result.Pixels);
    }

    [Fact]
    public void PixelScale_DividesBlockSize()
    {
        // 8×8 の画像を PixelScale 2・大きさ 8 で: 4 px ごとのブロックになる
        var image = TestBuffers.DistinctOpaque(8, 8);

        var result = Mosaic(image, 8, pixelScale: 2);

        TestBuffers.AssertSameImage(Mosaic(image, 4), result);
        Assert.NotEqual(TestBuffers.PixelAt(result, 3, 0), TestBuffers.PixelAt(result, 4, 0));
    }

    [Fact]
    public void PixelScale_FractionalSize_RoundsEachBoundary()
    {
        // 大きさ 5 ÷ PixelScale 2 = 2.5: 境目は 2.5 → 3、5、7.5 → 8 で、ブロックは 0〜2・3〜4・5〜7・8〜9
        var image = TestBuffers.DistinctOpaque(10, 1);

        var result = Mosaic(image, 5, pixelScale: 2);

        int[] starts = { 0, 3, 5, 8, 10 };
        for (int b = 0; b + 1 < starts.Length; b++)
        {
            var expected = Average(image, starts[b], 0, starts[b + 1], 1);
            for (int x = starts[b]; x < starts[b + 1]; x++)
                Assert.Equal(expected, TestBuffers.PixelAt(result, x, 0));
        }
    }

    [Theory]
    [InlineData(2, 2)]     // 割ると 1: 表示の 1 px より大きくないので、何もしない
    [InlineData(3, 4)]     // 割ると 1 より小さい
    public void PixelScale_SizeNotLargerThanOnePixel_DoesNothing(int size, double pixelScale)
    {
        var image = TestBuffers.Distinct(8, 6);

        Assert.Same(image, Mosaic(image, size, pixelScale));
    }

    [Fact]
    public void LargeImage_DoesNotChangeInput()
    {
        var image = TestBuffers.Distinct(250, 120);
        var before = image.Pixels.ToArray();

        var result = Mosaic(image, 16);

        Assert.Equal(before, image.Pixels);
        Assert.NotSame(image.Pixels, result.Pixels);
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Size(4), new FilterContext(1, cts.Token)));
    }

    /// <summary>
    /// 期待する平均の色（B・G・R・A をまとめた値）。乗算済みアルファの実数で平均し、
    /// 色は Σ(色 × アルファ) ÷ Σアルファ、アルファは Σアルファ ÷ 画素数 を四捨五入する
    /// </summary>
    private static uint Average(ImageBuffer image, int x0, int y0, int x1, int y1)
    {
        double b = 0, g = 0, r = 0, a = 0;
        int count = 0;
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            int i = (y * image.Width + x) * 4;
            double alpha = image.Pixels[i + 3];
            b += image.Pixels[i] * alpha;
            g += image.Pixels[i + 1] * alpha;
            r += image.Pixels[i + 2] * alpha;
            a += alpha;
            count++;
        }
        if (a == 0) return 0;
        static uint Round(double v) => (uint)Math.Round(v, MidpointRounding.AwayFromZero);
        return Round(b / a) | Round(g / a) << 8 | Round(r / a) << 16 | Round(a / count) << 24;
    }
}
