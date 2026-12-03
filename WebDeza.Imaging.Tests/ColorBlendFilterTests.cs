using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>カラー合成（設計書 F-06、E51）</summary>
public class ColorBlendFilterTests
{
    private readonly ColorBlendFilter _filter = new();

    private ParameterValues Values(string color = "#000000", int opacity = 0)
        => ParameterValues.Defaults(_filter.Parameters)
            .With(ColorBlendFilter.ColorKey, color)
            .With(ColorBlendFilter.OpacityKey, opacity);

    private ImageBuffer Apply(ImageBuffer source, ParameterValues values)
        => _filter.Apply(source, values, FilterContext.ForExport());

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("color-blend", "カラー合成"), (_filter.Id, _filter.DisplayName));
        Assert.Equal(new[] { "color", "opacity" }, _filter.Parameters.Select(p => p.Key));
        Assert.Equal(new[] { "合成する色", "不透明度" }, _filter.Parameters.Select(p => p.DisplayName));

        var (color, opacity) = (_filter.Parameters[0], _filter.Parameters[1]);
        Assert.Equal((ParameterKind.Color, "#000000"), (color.Kind, color.Default));
        Assert.Equal((ParameterKind.Integer, 0.0, 100.0, "%", 0), (opacity.Kind, opacity.Min, opacity.Max, opacity.Unit, Convert.ToInt32(opacity.Default)));
    }

    // ---------------------------------------------------------------- E51

    [Fact]
    public void OpacityZero_IsIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Values("#FF0000", 0)));
        Assert.False(_filter.IsIdentity(Values(opacity: 1)));

        var source = TestBuffers.Distinct(8, 6);
        Assert.Same(source, Apply(source, Values("#FF0000", 0)));
    }

    [Fact]
    public void Opacity100_AllBecomeTheColor_KeepingAlpha()
    {
        var image = TestBuffers.Distinct(20, 10); // 半透明を含む

        var result = Apply(image, Values("#3366CC", 100));

        for (int i = 0; i < image.Pixels.Length; i += 4)
            Assert.Equal(new byte[] { 0xCC, 0x66, 0x33, image.Pixels[i + 3] }, result.Pixels.AsSpan(i, 4).ToArray());
    }

    [Fact]
    public void WhiteHalfOnBlack_Is128()
    {
        // 0 × 0.5 + 255 × 0.5 = 127.5 → 128
        var black = PasteTests.Solid(4, 3, 0xFF000000u);

        var result = Apply(black, Values("#FFFFFF", 50));

        TestBuffers.AssertSameImage(PasteTests.Solid(4, 3, 0xFF808080u), result);
    }

    [Fact]
    public void MatchesFormulaForEveryPixel()
    {
        var image = TestBuffers.Distinct(40, 30);
        byte[] color = [0x9A, 0x45, 0xE1]; // B・G・R（#E1459A）

        var result = Apply(image, Values("#e1459a", 37)); // 小文字でもよい

        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            for (int c = 0; c < 3; c++)
            {
                decimal value = image.Pixels[i + c] * 0.63m + color[c] * 0.37m;
                Assert.Equal((byte)Math.Round(value, MidpointRounding.AwayFromZero), result.Pixels[i + c]);
            }
            Assert.Equal(image.Pixels[i + 3], result.Pixels[i + 3]);
        }
    }

    [Fact]
    public void Transparent_StaysTransparent_AndOpacityAndInputDoNotChange()
    {
        var transparent = PasteTests.Solid(3, 3, 0x00000000u);
        Assert.All(Enumerable.Range(0, 9), i => Assert.Equal(0, Apply(transparent, Values("#FFFFFF", 80)).Pixels[i * 4 + 3]));

        var image = TestBuffers.Distinct(30, 20);
        var before = image.Pixels.ToArray();
        Assert.False(Apply(image, Values("#FFFFFF", 80)).IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(TestBuffers.DistinctOpaque(5, 5), Values("#FFFFFF", 80)).IsOpaque);
    }

    [Fact]
    public void InvalidColor_UsesDefaultBlack()
    {
        var image = TestBuffers.Distinct(10, 8);

        TestBuffers.AssertSameImage(Apply(image, Values("#000000", 40)), Apply(image, Values("red", 40)));
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Values(opacity: 50), new FilterContext(1, cts.Token)));
    }
}
