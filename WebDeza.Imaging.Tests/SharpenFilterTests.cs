using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>シャープ（設計書 F-06、E47）</summary>
public class SharpenFilterTests
{
    private readonly SharpenFilter _filter = new();

    private ParameterValues Values(int amount = 0, double radius = 1.0, int threshold = 0)
        => ParameterValues.Defaults(_filter.Parameters)
            .With(SharpenFilter.AmountKey, amount)
            .With(SharpenFilter.RadiusKey, radius)
            .With(SharpenFilter.ThresholdKey, threshold);

    private ImageBuffer Apply(ImageBuffer source, ParameterValues values, double pixelScale = 1)
        => _filter.Apply(source, values, new FilterContext(pixelScale, CancellationToken.None));

    /// <summary>左半分が 64、右半分が 192 の灰色（不透明）</summary>
    private static ImageBuffer Halves(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                byte v = x < width / 2 ? (byte)64 : (byte)192;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (v, v, v, 255);
            }
        return ImageBuffer.Create(width, height, pixels);
    }

    private static byte Red(ImageBuffer image, int x, int y) => image.Pixels[(y * image.Width + x) * 4 + 2];

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("sharpen", "シャープ"), (_filter.Id, _filter.DisplayName));
        Assert.Equal(new[] { "amount", "radius", "threshold" }, _filter.Parameters.Select(p => p.Key));
        Assert.Equal(new[] { "量", "半径", "しきい値" }, _filter.Parameters.Select(p => p.DisplayName));

        var (amount, radius, threshold) = (_filter.Parameters[0], _filter.Parameters[1], _filter.Parameters[2]);
        Assert.Equal((ParameterKind.Integer, 0.0, 300.0, "%", 0), (amount.Kind, amount.Min, amount.Max, amount.Unit, Convert.ToInt32(amount.Default)));
        Assert.Equal((ParameterKind.Number, 0.1, 20.0, 0.1, "px", 1.0), (radius.Kind, radius.Min, radius.Max, radius.Step, radius.Unit, Convert.ToDouble(radius.Default)));
        Assert.Equal((ParameterKind.Integer, 0.0, 255.0, 0), (threshold.Kind, threshold.Min, threshold.Max, Convert.ToInt32(threshold.Default)));
    }

    // ---------------------------------------------------------------- E47

    [Fact]
    public void AmountZero_IsIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Values(amount: 0, radius: 5, threshold: 10)));
        Assert.False(_filter.IsIdentity(Values(amount: 1)));

        var source = TestBuffers.Distinct(8, 6);
        Assert.Same(source, Apply(source, Values()));
    }

    [Theory]
    [InlineData(0xFF336699u)]   // 不透明
    [InlineData(0x80C86432u)]   // 半透明
    public void SolidColor_DoesNotChange(uint bgra)
    {
        var image = PasteTests.Solid(30, 20, bgra);

        TestBuffers.AssertSameImage(image, Apply(image, Values(amount: 300, radius: 5)));
    }

    [Fact]
    public void Edge_DarkSideDarker_BrightSideBrighter_FarSideUnchanged()
    {
        // 左が 64・右が 192 の縦の境目（x = 20）に、量 100・半径 2
        var result = Apply(Halves(40, 6), Values(amount: 100, radius: 2));

        Assert.True(Red(result, 19, 3) < 64, $"暗い側 {Red(result, 19, 3)}");
        Assert.True(Red(result, 20, 3) > 192, $"明るい側 {Red(result, 20, 3)}");
        for (int x = 0; x < 40; x++)
        {
            Assert.True(x < 20 ? Red(result, x, 3) <= 64 : Red(result, x, 3) >= 192, $"x = {x}");
            if (x <= 10 || x >= 30) Assert.Equal(x < 20 ? 64 : 192, Red(result, x, 3)); // 離れた所は変わらない
        }
    }

    [Fact]
    public void ThresholdMax_DoesNotChange()
    {
        var image = Halves(40, 6);

        TestBuffers.AssertSameImage(image, Apply(image, Values(amount: 100, radius: 2, threshold: 255)));
    }

    [Fact]
    public void MatchesFormulaForEveryPixel()
    {
        // v' = v + 量 ÷ 100 × (v − ぼかした v)。差がしきい値以下のチャンネルは変えない
        var image = TestBuffers.Distinct(40, 30);
        var blurred = new BlurFilter().Apply(image, ParameterValues.Empty.With(BlurFilter.RadiusKey, 1.5), FilterContext.ForExport());

        var result = Apply(image, Values(amount: 150, radius: 1.5, threshold: 10));

        bool changed = false, kept = false;
        for (int i = 0; i < image.Pixels.Length; i++)
        {
            if (i % 4 == 3)
            {
                Assert.Equal(image.Pixels[i], result.Pixels[i]); // アルファは変えない
                continue;
            }
            int v = image.Pixels[i], difference = v - blurred.Pixels[i];
            byte expected = Math.Abs(difference) <= 10
                ? (byte)v
                : (byte)Math.Clamp(Math.Round(v + 1.5m * difference, MidpointRounding.AwayFromZero), 0, 255);
            Assert.Equal(expected, result.Pixels[i]);
            changed |= expected != v;
            kept |= difference != 0 && Math.Abs(difference) <= 10;
        }
        Assert.True(changed && kept);
    }

    [Fact]
    public void PixelScale_DividesRadius()
    {
        var image = TestBuffers.Distinct(50, 40);

        TestBuffers.AssertSameImage(Apply(image, Values(amount: 120, radius: 2)), Apply(image, Values(amount: 120, radius: 4), pixelScale: 2));
    }

    [Fact]
    public void Alpha_AndOpacity_DoNotChange_AndInputDoesNotChange()
    {
        var image = TestBuffers.Distinct(30, 20); // 半透明を含む
        var before = image.Pixels.ToArray();

        var result = Apply(image, Values(amount: 200, radius: 3));

        for (int i = 3; i < image.Pixels.Length; i += 4) Assert.Equal(image.Pixels[i], result.Pixels[i]);
        Assert.False(result.IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(TestBuffers.DistinctOpaque(5, 5), Values(amount: 200)).IsOpaque);
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Values(amount: 100), new FilterContext(1, cts.Token)));
    }
}
