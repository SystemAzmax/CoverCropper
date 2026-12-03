using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>レンガ模様（設計書 F-06、E54）</summary>
public class BrickFilterTests
{
    private readonly BrickFilter _filter = new();

    private const uint Joint = 0xFFC0C0C0u;

    private static ParameterValues Values(int width = 18, int height = 12, bool bevel = true, bool offset = true)
        => ParameterValues.Empty
            .With(BrickFilter.WidthKey, width)
            .With(BrickFilter.HeightKey, height)
            .With(BrickFilter.BevelKey, bevel)
            .With(BrickFilter.OffsetKey, offset);

    private ImageBuffer Apply(ImageBuffer source, ParameterValues values, double pixelScale = 1)
        => _filter.Apply(source, values, new FilterContext(pixelScale, CancellationToken.None));

    private static uint At(ImageBuffer image, int x, int y) => TestBuffers.PixelAt(image, x, y);

    /// <summary>B・G・R が同じ値の不透明な灰色</summary>
    private static uint Gray(int v) => 0xFF000000u | (uint)(v << 16 | v << 8 | v);

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("brick", "レンガ模様"), (_filter.Id, _filter.DisplayName));
        Assert.Equal(new[] { "width", "height", "bevel", "offset" }, _filter.Parameters.Select(p => p.Key));
        Assert.Equal(new[] { "レンガの幅", "レンガの高さ", "枠を立体的にする", "1 段ごとにずらす" }, _filter.Parameters.Select(p => p.DisplayName));

        var p = _filter.Parameters;
        Assert.Equal((ParameterKind.Integer, 4.0, 200.0, "px", 18), (p[0].Kind, p[0].Min, p[0].Max, p[0].Unit, Convert.ToInt32(p[0].Default)));
        Assert.Equal((ParameterKind.Integer, 4.0, 200.0, "px", 12), (p[1].Kind, p[1].Min, p[1].Max, p[1].Unit, Convert.ToInt32(p[1].Default)));
        Assert.Equal((ParameterKind.Boolean, true), (p[2].Kind, p[2].Default));
        Assert.Equal((ParameterKind.Boolean, true), (p[3].Kind, p[3].Default));
    }

    // ---------------------------------------------------------------- E54

    [Fact]
    public void IsIdentity_AlwaysFalse()
    {
        Assert.False(_filter.IsIdentity(ParameterValues.Empty));
        Assert.False(_filter.IsIdentity(ParameterValues.Defaults(_filter.Parameters)));
        Assert.False(_filter.IsIdentity(Values(width: 4, height: 4, bevel: false, offset: false)));
    }

    [Fact]
    public void SolidColor_NoBevelNoOffset_InsideKeepsColor_RightAndBottomAreJoint()
    {
        var image = PasteTests.Solid(20, 9, 0xFF336699u);

        var result = Apply(image, Values(width: 6, height: 4, bevel: false, offset: false));

        // レンガは x = 0〜5・6〜11・12〜17・18〜19（半端）、y = 0〜3・4〜7・8（半端）。右と下の 1 px が目地
        for (int y = 0; y < 9; y++)
            for (int x = 0; x < 20; x++)
            {
                bool joint = x % 6 == 5 || x == 19 || y % 4 == 3 || y == 8;
                Assert.Equal(joint ? Joint : 0xFF336699u, At(result, x, y));
            }
    }

    [Fact]
    public void TwoColors_EachBrickIsItsAverage()
    {
        // 左の 3 列が黒・残りが白で、幅 6 のレンガ: 1 つ目のレンガは黒と白が半々で 128（127.5）、2 つ目は白
        var image = PasteTests.Solid(12, 4, 0xFFFFFFFFu);
        for (int y = 0; y < 4; y++) image.Pixels.AsSpan(y * 12 * 4, 3 * 4).Fill(0);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 3; x++) image.Pixels[(y * 12 + x) * 4 + 3] = 255;

        var result = Apply(image, Values(width: 6, height: 4, bevel: false, offset: false));

        Assert.Equal(Gray(128), At(result, 0, 0));
        Assert.Equal(Gray(128), At(result, 4, 2));
        Assert.Equal(Gray(255), At(result, 6, 0));
        Assert.Equal(Joint, At(result, 5, 0));
    }

    [Fact]
    public void Offset_OddCoursesShiftByHalfWidth()
    {
        var image = PasteTests.Solid(20, 8, 0xFF336699u);

        var result = Apply(image, Values(width: 6, height: 4, bevel: false, offset: true));

        // 0 段目の目地は x = 5・11・17・19、1 段目は 3 px ずれて x = 2・8・14・19（左端は幅 3 の半端なレンガ）
        for (int x = 0; x < 20; x++)
        {
            Assert.Equal(x is 5 or 11 or 17 or 19 ? Joint : 0xFF336699u, At(result, x, 1));
            Assert.Equal(x is 2 or 8 or 14 or 19 ? Joint : 0xFF336699u, At(result, x, 5));
        }
    }

    [Fact]
    public void Bevel_TopAndLeftLighter_BottomAndRightDarker()
    {
        var image = PasteTests.Solid(8, 6, Gray(100));

        var result = Apply(image, Values(width: 8, height: 6, bevel: true, offset: false));

        // レンガは 8×6 が 1 つ。目地は x = 7・y = 5。上の段（y = 0）と左の列は白と半々（177.5 → 178）、
        // 下の段（y = 4）と右の列（x = 6）は黒と半々（50）。右上の角は明るく、左下の角は暗い
        for (int x = 0; x < 7; x++)
        {
            Assert.Equal(Gray(178), At(result, x, 0));
            Assert.Equal(Gray(50), At(result, x, 4));
        }
        for (int y = 1; y < 4; y++)
        {
            Assert.Equal(Gray(178), At(result, 0, y));
            Assert.Equal(Gray(50), At(result, 6, y));
            for (int x = 1; x < 6; x++) Assert.Equal(Gray(100), At(result, x, y));
        }
        Assert.Equal(Joint, At(result, 7, 0));
        Assert.Equal(Joint, At(result, 3, 5));
    }

    [Fact]
    public void Transparency_IsAveraged_AndTransparentStaysTransparent()
    {
        var transparent = PasteTests.Solid(12, 8, 0x00000000u);
        Assert.All(Enumerable.Range(0, 12 * 8), i => Assert.Equal(0u, At(Apply(transparent, Values()), i % 12, i / 12)));

        // 半透明の赤（アルファ 128）: 中も目地もアルファ 128
        var halfRed = PasteTests.Solid(12, 8, 0x80FF0000u);
        var result = Apply(halfRed, Values(width: 6, height: 4, bevel: false, offset: false));
        Assert.Equal(0x80FF0000u, At(result, 0, 0));
        Assert.Equal(0x80C0C0C0u, At(result, 5, 0));
        Assert.False(result.IsOpaque);
    }

    [Fact]
    public void PixelScale_DividesSize()
    {
        var image = TestBuffers.Distinct(40, 30);

        var direct = Apply(image, Values(width: 6, height: 4));
        var scaled = Apply(image, Values(width: 12, height: 8), pixelScale: 2);

        TestBuffers.AssertSameImage(direct, scaled);
    }

    [Fact]
    public void TinyBrickAfterScaling_IsAtLeast2px()
    {
        var image = TestBuffers.DistinctOpaque(10, 6);

        // 4 ÷ 10 = 0.4 → 2 px のレンガ（目地のほかに 1 px）: 奇数の列と行が目地で、残りの 1 px がレンガの色
        var scaled = Apply(image, Values(width: 4, height: 4, bevel: false, offset: false), pixelScale: 10);

        for (int y = 0; y < 6; y++)
            for (int x = 0; x < 10; x++)
                Assert.Equal(x % 2 == 1 || y % 2 == 1, At(scaled, x, y) == Joint);
    }

    [Fact]
    public void Opacity_AndInput_DoNotChange()
    {
        Assert.True(Apply(TestBuffers.DistinctOpaque(20, 10), Values()).IsOpaque);

        var image = TestBuffers.Distinct(20, 10);
        var before = image.Pixels.ToArray();
        Apply(image, Values());
        Assert.Equal(before, image.Pixels);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void InvalidPixelScale_Throws(double pixelScale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Apply(TestBuffers.Distinct(4, 4), Values(), pixelScale));
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Values(), new FilterContext(1, cts.Token)));
    }
}
