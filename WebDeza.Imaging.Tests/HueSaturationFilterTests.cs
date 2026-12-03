using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>色相・彩度調整（設計書 F-06、E46）</summary>
public class HueSaturationFilterTests
{
    private readonly HueSaturationFilter _filter = new();

    private ParameterValues Values(int hue = 0, int saturation = 0)
        => ParameterValues.Defaults(_filter.Parameters)
            .With(HueSaturationFilter.HueKey, hue)
            .With(HueSaturationFilter.SaturationKey, saturation);

    private ImageBuffer Apply(ImageBuffer source, ParameterValues values)
        => _filter.Apply(source, values, FilterContext.ForExport());

    /// <summary>1 画素の画像（R・G・B・A で指定）</summary>
    private static ImageBuffer Pixel(byte r, byte g, byte b, byte a = 255)
        => ImageBuffer.Create(1, 1, [b, g, r, a]);

    private static (byte R, byte G, byte B) Rgb(ImageBuffer image, int index = 0)
    {
        int i = index * 4;
        return (image.Pixels[i + 2], image.Pixels[i + 1], image.Pixels[i]);
    }

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("hue-saturation", "色相・彩度調整"), (_filter.Id, _filter.DisplayName));
        Assert.Equal(new[] { "hue", "saturation" }, _filter.Parameters.Select(p => p.Key));
        Assert.Equal(new[] { "色相", "彩度" }, _filter.Parameters.Select(p => p.DisplayName));

        var (hue, saturation) = (_filter.Parameters[0], _filter.Parameters[1]);
        Assert.Equal((ParameterKind.Integer, -180.0, 180.0, "°", 0), (hue.Kind, hue.Min, hue.Max, hue.Unit, Convert.ToInt32(hue.Default)));
        Assert.Equal((ParameterKind.Integer, -100.0, 100.0, 0), (saturation.Kind, saturation.Min, saturation.Max, Convert.ToInt32(saturation.Default)));
    }

    // ---------------------------------------------------------------- E46

    [Fact]
    public void Defaults_AreIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Values()));
        Assert.False(_filter.IsIdentity(Values(hue: 1)));
        Assert.False(_filter.IsIdentity(Values(saturation: -1)));

        var source = TestBuffers.Distinct(8, 6);
        Assert.Same(source, Apply(source, Values()));
    }

    [Theory]
    [InlineData(120, 0, 255, 0)]    // 赤 → 緑
    [InlineData(-120, 0, 0, 255)]   // 赤 → 青
    [InlineData(60, 255, 255, 0)]   // 赤 → 黄
    [InlineData(180, 0, 255, 255)]  // 赤 → シアン
    [InlineData(-180, 0, 255, 255)]
    public void Hue_RotatesRed(int hue, byte r, byte g, byte b)
    {
        Assert.Equal((r, g, b), Rgb(Apply(Pixel(255, 0, 0), Values(hue: hue))));
    }

    [Fact]
    public void Hue_KeepsHslSaturationAndLightness()
    {
        // HSL の彩度と輝度を変えない = 各画素の R・G・B の最大と最小が変わらない
        var image = TestBuffers.Distinct(40, 30);

        var result = Apply(image, Values(hue: 37));

        bool changed = false;
        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            byte[] before = [image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2]];
            byte[] after = [result.Pixels[i], result.Pixels[i + 1], result.Pixels[i + 2]];
            Assert.Equal((before.Max(), before.Min()), (after.Max(), after.Min()));
            changed |= !before.SequenceEqual(after);
        }
        Assert.True(changed);
    }

    [Fact]
    public void Hue_GoesHalfwayBetweenPrimaries()
    {
        // (200, 50, 50) を +30°: 最大 200・最小 50 のまま、G が中間の 125 になる（色相 30° の橙）
        Assert.Equal(((byte)200, (byte)125, (byte)50), Rgb(Apply(Pixel(200, 50, 50), Values(hue: 30))));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-180)]
    public void Hue_DoesNotChangeGray(int hue)
    {
        var image = ImageBuffer.Create(3, 1, [0, 0, 0, 255, 128, 128, 128, 255, 255, 255, 255, 255]);

        TestBuffers.AssertSameImage(image, Apply(image, Values(hue: hue)));
    }

    [Fact]
    public void SaturationMinus100_IsSameAsGrayscale()
    {
        // R = G = B = Y。グレイスケールと全画素同じ
        var image = TestBuffers.Distinct(40, 30);

        var result = Apply(image, Values(saturation: -100));

        TestBuffers.AssertSameImage(new GrayscaleFilter().Apply(image, ParameterValues.Empty, FilterContext.ForExport()), result);
    }

    [Fact]
    public void SaturationMinus100_RoundsExactHalfAwayFromZero()
    {
        // (0, 36, 12): Y = 22.5 ちょうど → 23（実数で計算すると 22.4999… になって 22 に丸まる）
        Assert.Equal(((byte)23, (byte)23, (byte)23), Rgb(Apply(Pixel(0, 36, 12), Values(saturation: -100))));
    }

    [Theory]
    [InlineData(37)]
    [InlineData(-64)]
    [InlineData(100)]
    public void Saturation_MatchesFormulaForEveryPixel(int saturation)
    {
        var image = TestBuffers.Distinct(40, 30);

        var result = Apply(image, Values(saturation: saturation));

        decimal factor = 1 + saturation / 100m;
        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            decimal y = 0.299m * image.Pixels[i + 2] + 0.587m * image.Pixels[i + 1] + 0.114m * image.Pixels[i];
            for (int c = 0; c < 3; c++)
            {
                decimal value = y + (image.Pixels[i + c] - y) * factor;
                Assert.Equal((byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255), result.Pixels[i + c]);
            }
        }
    }

    [Fact]
    public void HueThenSaturation_RoundedOnce()
    {
        // (200, 50, 50) を +30° → (200, 125, 50)、続けて彩度 −50: Y = 0.299 × 200 + 0.587 × 125 + 0.114 × 50 = 138.875
        // R = 138.875 + 61.125 × 0.5 = 169.4375 → 169、G = 131.9375 → 132、B = 94.4375 → 94
        Assert.Equal(((byte)169, (byte)132, (byte)94),Rgb(Apply(Pixel(200, 50, 50), Values(hue: 30, saturation: -50))));
    }

    [Fact]
    public void SaturationPlus100_OnGray_DoesNotChange()
    {
        var image = ImageBuffer.Create(3, 1, [0, 0, 0, 255, 77, 77, 77, 255, 255, 255, 255, 255]);

        TestBuffers.AssertSameImage(image, Apply(image, Values(saturation: 100)));
    }

    [Fact]
    public void Alpha_AndOpacity_DoNotChange_AndInputDoesNotChange()
    {
        var image = TestBuffers.Distinct(30, 20); // 半透明を含む
        var before = image.Pixels.ToArray();

        var result = Apply(image, Values(hue: 45, saturation: 30));

        for (int i = 3; i < image.Pixels.Length; i += 4) Assert.Equal(image.Pixels[i], result.Pixels[i]);
        Assert.False(result.IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(TestBuffers.DistinctOpaque(5, 5), Values(hue: 45)).IsOpaque);
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Values(hue: 10), new FilterContext(1, cts.Token)));
    }
}
