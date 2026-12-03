using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>ガンマ・レベル補正（設計書 F-06、E45）</summary>
public class LevelsFilterTests
{
    private readonly LevelsFilter _filter = new();

    private ParameterValues Values(int black = 0, int white = 255, double gamma = 1.0)
        => ParameterValues.Defaults(_filter.Parameters)
            .With(LevelsFilter.BlackKey, black)
            .With(LevelsFilter.WhiteKey, white)
            .With(LevelsFilter.GammaKey, gamma);

    private ImageBuffer Apply(ImageBuffer source, ParameterValues values)
        => _filter.Apply(source, values, FilterContext.ForExport());

    /// <summary>B・G・R がすべて同じ値の 1 画素を並べた画像（値ごとに 1 画素）</summary>
    private static ImageBuffer Grays(params byte[] values)
    {
        var pixels = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = (values[i], values[i], values[i], 255);
        return ImageBuffer.Create(values.Length, 1, pixels);
    }

    /// <summary>各画素の R（Grays で作った画像では B・G・R が同じ）</summary>
    private static byte[] Reds(ImageBuffer image)
        => Enumerable.Range(0, image.Width * image.Height).Select(i => image.Pixels[i * 4 + 2]).ToArray();

    private static readonly byte[] AllValues = Enumerable.Range(0, 256).Select(v => (byte)v).ToArray();

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("levels", "ガンマ・レベル補正"), (_filter.Id, _filter.DisplayName));
        Assert.Equal(new[] { "black", "white", "gamma" }, _filter.Parameters.Select(p => p.Key));
        Assert.Equal(new[] { "入力の黒", "入力の白", "ガンマ" }, _filter.Parameters.Select(p => p.DisplayName));

        var (black, white, gamma) = (_filter.Parameters[0], _filter.Parameters[1], _filter.Parameters[2]);
        Assert.Equal((ParameterKind.Integer, 0.0, 254.0, 0), (black.Kind, black.Min, black.Max, Convert.ToInt32(black.Default)));
        Assert.Equal((ParameterKind.Integer, 1.0, 255.0, 255), (white.Kind, white.Min, white.Max, Convert.ToInt32(white.Default)));
        Assert.Equal((ParameterKind.Number, 0.1, 5.0, 0.01, 1.0), (gamma.Kind, gamma.Min, gamma.Max, gamma.Step, Convert.ToDouble(gamma.Default)));
    }

    // ---------------------------------------------------------------- E45

    [Fact]
    public void Defaults_AreIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Values()));
        Assert.False(_filter.IsIdentity(Values(black: 1)));
        Assert.False(_filter.IsIdentity(Values(white: 254)));
        Assert.False(_filter.IsIdentity(Values(gamma: 1.01)));

        var source = TestBuffers.Distinct(8, 6);
        Assert.Same(source, Apply(source, Values()));
    }

    [Fact]
    public void BlackAndWhite_StretchTheRange()
    {
        // 黒 64・白 191: 64 以下は 0、191 以上は 255。間は (v − 64) ÷ 127 × 255
        var result = Reds(Apply(Grays(AllValues), Values(black: 64, white: 191)));

        for (int v = 0; v < 256; v++)
        {
            byte expected = v <= 64 ? (byte)0
                : v >= 191 ? (byte)255
                : (byte)Math.Round((v - 64) / 127.0 * 255, MidpointRounding.AwayFromZero);
            Assert.Equal(expected, result[v]);
        }
        Assert.Equal(new byte[] { 126, 129 }, new[] { result[127], result[128] }); // 126.496 → 126、128.504 → 129
    }

    [Fact]
    public void Gamma_GreaterThanOne_Brightens()
    {
        // ガンマ 2 で 128: 255 × (128 ÷ 255)^0.5 = 180.67 → 181。ガンマ 0.5 では 64.25 → 64。黒と白は変わらない
        Assert.Equal(new byte[] { 181, 0, 255 }, Reds(Apply(Grays(128, 0, 255), Values(gamma: 2))));
        Assert.Equal(new byte[] { 64, 0, 255 }, Reds(Apply(Grays(128, 0, 255), Values(gamma: 0.5))));
    }

    [Fact]
    public void BlackNotBelowWhite_TreatsWhiteAsBlackPlusOne()
    {
        // 黒 200・白 100: 白 = 201 として計算する。例外にならず、200 以下は 0、201 以上は 255
        var result = Reds(Apply(Grays(AllValues), Values(black: 200, white: 100)));

        Assert.All(result.Take(201), v => Assert.Equal(0, v));
        Assert.All(result.Skip(201), v => Assert.Equal(255, v));
        // 黒と白が同じときも同じ
        Assert.Equal(result, Reds(Apply(Grays(AllValues), Values(black: 200, white: 200))));
    }

    [Fact]
    public void AllParameters_RoundedOnce()
    {
        // 黒 30・白 220・ガンマ 1.7: t を求めてからガンマをかけ、最後に 1 回だけ丸める
        var expected = AllValues.Select(v =>
        {
            double t = Math.Clamp((v - 30) / 190.0, 0, 1);
            return (byte)Math.Round(255 * Math.Pow(t, 1 / 1.7), MidpointRounding.AwayFromZero);
        }).ToArray();

        Assert.Equal(expected, Reds(Apply(Grays(AllValues), Values(black: 30, white: 220, gamma: 1.7))));
    }

    [Fact]
    public void GammaOutOfRange_IsClamped()
    {
        // 範囲外は範囲に丸める（0 → 0.1、10 → 5）
        Assert.Equal(Reds(Apply(Grays(AllValues), Values(gamma: 0.1))), Reds(Apply(Grays(AllValues), Values(gamma: 0))));
        Assert.Equal(Reds(Apply(Grays(AllValues), Values(gamma: 5))), Reds(Apply(Grays(AllValues), Values(gamma: 10))));
    }

    [Fact]
    public void Alpha_AndOpacity_DoNotChange_AndInputDoesNotChange()
    {
        var image = TestBuffers.Distinct(30, 20); // 半透明を含む
        var before = image.Pixels.ToArray();

        var result = Apply(image, Values(black: 20, white: 230, gamma: 1.5));

        for (int i = 3; i < image.Pixels.Length; i += 4) Assert.Equal(image.Pixels[i], result.Pixels[i]);
        Assert.False(result.IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(TestBuffers.DistinctOpaque(5, 5), Values(gamma: 1.5)).IsOpaque);
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Values(gamma: 2), new FilterContext(1, cts.Token)));
    }
}
