using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>ラスタ効果（設計書 F-06、E52）</summary>
public class RasterFilterTests
{
    private readonly RasterFilter _filter = new();

    private static ParameterValues Values(int period = 100, int amplitude = 0, int phase = 0,
        string margin = RasterFilter.FillMargin, string color = "#000000")
        => ParameterValues.Empty
            .With(RasterFilter.PeriodKey, period)
            .With(RasterFilter.AmplitudeKey, amplitude)
            .With(RasterFilter.PhaseKey, phase)
            .With(RasterFilter.MarginKey, margin)
            .With(RasterFilter.MarginColorKey, color);

    private ImageBuffer Apply(ImageBuffer source, ParameterValues values, double pixelScale = 1)
        => _filter.Apply(source, values, new FilterContext(pixelScale, CancellationToken.None));

    private static uint At(ImageBuffer image, int x, int y) => TestBuffers.PixelAt(image, x, y);

    /// <summary>設計書の式のとおりに、1 行ずつずらした画素を求める（素直な計算）</summary>
    private static uint[] Expected(ImageBuffer image, double period, double amplitude, int phase, bool wrap, uint fill)
    {
        var result = new uint[image.Width * image.Height];
        for (int y = 0; y < image.Height; y++)
        {
            int dx = (int)Math.Round(amplitude * Math.Sin(2 * Math.PI * y / period + phase * Math.PI / 180), MidpointRounding.AwayFromZero);
            for (int x = 0; x < image.Width; x++)
            {
                int sx = x - dx;
                result[y * image.Width + x] = sx >= 0 && sx < image.Width ? At(image, sx, y)
                    : wrap ? At(image, ((sx % image.Width) + image.Width) % image.Width, y)
                    : fill;
            }
        }
        return result;
    }

    private static uint[] All(ImageBuffer image)
        => Enumerable.Range(0, image.Width * image.Height).Select(i => At(image, i % image.Width, i / image.Width)).ToArray();

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("raster", "ラスタ効果"), (_filter.Id, _filter.DisplayName));
        Assert.Equal(new[] { "period", "amplitude", "phase", "margin", "marginColor" }, _filter.Parameters.Select(p => p.Key));
        Assert.Equal(new[] { "周期", "振幅", "開始位相", "余白の処理", "余白の色" }, _filter.Parameters.Select(p => p.DisplayName));

        var p = _filter.Parameters;
        Assert.Equal((ParameterKind.Integer, 2.0, 1000.0, "px", 100), (p[0].Kind, p[0].Min, p[0].Max, p[0].Unit, Convert.ToInt32(p[0].Default)));
        Assert.Equal((ParameterKind.Integer, 0.0, 500.0, "px", 0), (p[1].Kind, p[1].Min, p[1].Max, p[1].Unit, Convert.ToInt32(p[1].Default)));
        Assert.Equal((ParameterKind.Integer, 0.0, 360.0, "°", 0), (p[2].Kind, p[2].Min, p[2].Max, p[2].Unit, Convert.ToInt32(p[2].Default)));
        Assert.Equal((ParameterKind.Choice, "fill"), (p[3].Kind, p[3].Default));
        Assert.Equal(new[] { ("fill", "指定色で塗る"), ("wrap", "反対側に回り込む") }, p[3].Choices!.Select(c => (c.Value, c.DisplayName)));
        Assert.Equal((ParameterKind.Color, "#000000"), (p[4].Kind, p[4].Default));
    }

    // ---------------------------------------------------------------- E52

    [Fact]
    public void AmplitudeZero_IsIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Values(period: 4, amplitude: 0, phase: 90, margin: RasterFilter.WrapMargin)));
        Assert.False(_filter.IsIdentity(Values(amplitude: 1)));

        var source = TestBuffers.Distinct(8, 6);
        Assert.Same(source, Apply(source, Values(period: 4, amplitude: 0)));
    }

    [Fact]
    public void Period4Amplitude3Phase90_Row0ShiftsRight3_FillsLeftWithOpaqueColor()
    {
        var image = TestBuffers.Distinct(10, 4); // 半透明を含む

        var result = Apply(image, Values(period: 4, amplitude: 3, phase: 90, color: "#FF8000"));

        // 0 行目: sin(90°) = 1 → 右へ 3 px。左の 3 px は余白の色（不透明）
        for (int x = 0; x < 10; x++) Assert.Equal(x < 3 ? 0xFFFF8000u : At(image, x - 3, 0), At(result, x, 0));
        // 1 行目: sin(180°) ≒ 0 → ずれない。2 行目: sin(270°) = −1 → 左へ 3 px で、右の 3 px が余白の色
        for (int x = 0; x < 10; x++) Assert.Equal(At(image, x, 1), At(result, x, 1));
        for (int x = 0; x < 10; x++) Assert.Equal(x >= 7 ? 0xFFFF8000u : At(image, x + 3, 2), At(result, x, 2));
    }

    [Fact]
    public void Wrap_RightEdgeComesAroundToLeft()
    {
        var image = TestBuffers.Distinct(10, 4);

        var result = Apply(image, Values(period: 4, amplitude: 3, phase: 90, margin: RasterFilter.WrapMargin, color: "#FF8000"));

        // 0 行目: 右端の 3 px（x = 7・8・9）が左端に回る。余白の色は使わない
        for (int x = 0; x < 10; x++) Assert.Equal(At(image, (x + 7) % 10, 0), At(result, x, 0));
        for (int x = 0; x < 10; x++) Assert.Equal(At(image, (x + 3) % 10, 2), At(result, x, 2));
    }

    [Fact]
    public void PixelScale_DividesPeriodAndAmplitude()
    {
        var image = TestBuffers.Distinct(30, 20);

        var direct = Apply(image, Values(period: 4, amplitude: 3));
        var scaled = Apply(image, Values(period: 8, amplitude: 6), pixelScale: 2);

        TestBuffers.AssertSameImage(direct, scaled);
    }

    [Theory]
    [InlineData(RasterFilter.FillMargin)]
    [InlineData(RasterFilter.WrapMargin)]
    public void MatchesFormulaForEveryRow(string margin)
    {
        var image = TestBuffers.Distinct(40, 30); // 半透明を含む（アルファも一緒にずれる）

        var result = Apply(image, Values(period: 37, amplitude: 5, phase: 45, margin: margin, color: "#123456"));

        Assert.Equal(Expected(image, 37, 5, 45, margin == RasterFilter.WrapMargin, 0xFF123456u), All(result));
    }

    [Theory]
    [InlineData(RasterFilter.FillMargin)]
    [InlineData(RasterFilter.WrapMargin)]
    public void ShiftWiderThanImage_Works(string margin)
    {
        var image = TestBuffers.Distinct(10, 12);

        var result = Apply(image, Values(period: 12, amplitude: 27, phase: 30, margin: margin, color: "#FFFFFF"));

        Assert.Equal(Expected(image, 12, 27, 30, margin == RasterFilter.WrapMargin, 0xFFFFFFFFu), All(result));
    }

    [Fact]
    public void Opacity_AndInputDoNotChange()
    {
        var opaque = TestBuffers.DistinctOpaque(10, 8);
        Assert.True(Apply(opaque, Values(period: 4, amplitude: 3)).IsOpaque); // 余白の色は不透明

        var image = TestBuffers.Distinct(10, 8);
        var before = image.Pixels.ToArray();
        Assert.False(Apply(image, Values(period: 4, amplitude: 3, margin: RasterFilter.WrapMargin)).IsOpaque);
        Assert.Equal(before, image.Pixels);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void InvalidPixelScale_Throws(double pixelScale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Apply(TestBuffers.Distinct(4, 4), Values(amplitude: 1), pixelScale));
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Values(amplitude: 2), new FilterContext(1, cts.Token)));
    }
}
