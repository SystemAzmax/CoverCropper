using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>明度・コントラスト調整（設計書 F-06、E44）</summary>
public class BrightnessContrastFilterTests
{
    private readonly BrightnessContrastFilter _filter = new();

    private ParameterValues Values(int brightness = 0, int contrast = 0)
        => ParameterValues.Defaults(_filter.Parameters)
            .With(BrightnessContrastFilter.BrightnessKey, brightness)
            .With(BrightnessContrastFilter.ContrastKey, contrast);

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
        Assert.Equal("brightness-contrast", _filter.Id);
        Assert.Equal("明度・コントラスト調整", _filter.DisplayName);
        Assert.Equal(new[] { "brightness", "contrast" }, _filter.Parameters.Select(p => p.Key));
        Assert.Equal(new[] { "明度", "コントラスト" }, _filter.Parameters.Select(p => p.DisplayName));
        Assert.All(_filter.Parameters, p =>
        {
            Assert.Equal((ParameterKind.Integer, -100.0, 100.0), (p.Kind, p.Min, p.Max));
            Assert.Equal(0, Convert.ToInt32(p.Default));
        });
    }

    // ---------------------------------------------------------------- E44

    [Fact]
    public void Defaults_AreIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Values()));
        Assert.False(_filter.IsIdentity(Values(brightness: 1)));
        Assert.False(_filter.IsIdentity(Values(contrast: -1)));

        var source = TestBuffers.Distinct(8, 6);
        Assert.Same(source, Apply(source, Values()));
    }

    [Fact]
    public void BrightnessExtremes_MakeAllWhiteOrBlack()
    {
        Assert.All(Reds(Apply(Grays(AllValues), Values(brightness: 100))), v => Assert.Equal(255, v));
        Assert.All(Reds(Apply(Grays(AllValues), Values(brightness: -100))), v => Assert.Equal(0, v));
    }

    [Fact]
    public void BrightnessHalf_MovesHalfwayToWhiteOrBlack()
    {
        // +50: 0 → 127.5 → 128、255 → 255、100 → 177.5 → 178
        Assert.Equal(new byte[] { 128, 255, 178 }, Reds(Apply(Grays(0, 255, 100), Values(brightness: 50))));
        // −50: 255 → 127.5 → 128、0 → 0、101 → 50.5 → 51
        Assert.Equal(new byte[] { 128, 0, 51 }, Reds(Apply(Grays(255, 0, 101), Values(brightness: -50))));
    }

    [Fact]
    public void Contrast_SameAsBasicAdjust()
    {
        // +100（k = 2）で 32 → 0・224 → 255・128 → 128.5 → 129、−100（k = 0.5）で 0 → 64・255 → 191（基本補正の E10 と同じ）
        Assert.Equal(new byte[] { 0, 255, 129 }, Reds(Apply(Grays(32, 224, 128), Values(contrast: 100))));
        Assert.Equal(new byte[] { 64, 191 }, Reds(Apply(Grays(0, 255), Values(contrast: -100))));
    }

    [Fact]
    public void BrightnessThenContrast_RoundedOnce()
    {
        // 明度 +10 → コントラスト +50 の順に、実数のまま続けて計算し、最後に 1 回だけ丸める
        double k = Math.Pow(2, 0.5);
        var expected = AllValues.Select(v =>
        {
            double value = v + (255 - v) * 0.1;
            return (byte)Math.Clamp(Math.Round((value - 127.5) * k + 127.5, MidpointRounding.AwayFromZero), 0, 255);
        }).ToArray();

        Assert.Equal(expected, Reds(Apply(Grays(AllValues), Values(brightness: 10, contrast: 50))));
    }

    [Fact]
    public void Alpha_AndOpacity_DoNotChange_AndInputDoesNotChange()
    {
        var image = TestBuffers.Distinct(30, 20); // 半透明を含む
        var before = image.Pixels.ToArray();

        var result = Apply(image, Values(brightness: 30, contrast: -20));

        for (int i = 3; i < image.Pixels.Length; i += 4) Assert.Equal(image.Pixels[i], result.Pixels[i]);
        Assert.False(result.IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(TestBuffers.DistinctOpaque(5, 5), Values(brightness: 30)).IsOpaque);
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Values(brightness: 10), new FilterContext(1, cts.Token)));
    }
}
