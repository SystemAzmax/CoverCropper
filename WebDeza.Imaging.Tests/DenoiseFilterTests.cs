using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

/// <summary>ノイズ除去（設計書 F-06、E50）</summary>
public class DenoiseFilterTests
{
    private readonly DenoiseFilter _filter = new();

    private static ParameterValues Radius(int radius) => ParameterValues.Empty.With(DenoiseFilter.RadiusKey, radius);

    private ImageBuffer Apply(ImageBuffer source, int radius, double pixelScale = 1)
        => _filter.Apply(source, Radius(radius), new FilterContext(pixelScale, CancellationToken.None));

    /// <summary>窓の中の値を並べて中央値を求める素直な計算（端は端の画素を外へ延ばす）</summary>
    private static byte[] BruteForce(ImageBuffer image, int radius)
    {
        int width = image.Width, height = image.Height;
        var result = new byte[image.Pixels.Length];
        var window = new List<byte>();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    window.Clear();
                    for (int dy = -radius; dy <= radius; dy++)
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            int sx = Math.Clamp(x + dx, 0, width - 1), sy = Math.Clamp(y + dy, 0, height - 1);
                            window.Add(image.Pixels[(sy * width + sx) * 4 + c]);
                        }
                    window.Sort();
                    result[i + c] = window[window.Count / 2];
                }
                result[i + 3] = image.Pixels[i + 3];
            }
        return result;
    }

    // ---------------------------------------------------------------- 記述

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal(("denoise", "ノイズ除去"), (_filter.Id, _filter.DisplayName));
        var radius = Assert.Single(_filter.Parameters);
        Assert.Equal(("radius", "半径", ParameterKind.Integer, 0.0, 10.0, "px", 0),
            (radius.Key, radius.DisplayName, radius.Kind, radius.Min, radius.Max, radius.Unit, Convert.ToInt32(radius.Default)));
    }

    // ---------------------------------------------------------------- E50

    [Fact]
    public void RadiusZero_IsIdentity()
    {
        Assert.True(_filter.IsIdentity(ParameterValues.Empty));
        Assert.True(_filter.IsIdentity(Radius(0)));
        Assert.False(_filter.IsIdentity(Radius(1)));

        var source = TestBuffers.Distinct(8, 6);
        Assert.Same(source, Apply(source, 0));
    }

    [Fact]
    public void SinglePixelDot_Disappears()
    {
        var solid = PasteTests.Solid(9, 7, 0xFF336699u);
        var dotted = PasteTests.Solid(9, 7, 0xFF336699u);
        dotted.Pixels.AsSpan((3 * 9 + 4) * 4, 3).Fill(255); // (4, 3) を白にする

        TestBuffers.AssertSameImage(solid, Apply(dotted, 1));
    }

    [Fact]
    public void VerticalBoundary_DoesNotMove()
    {
        // 左が黒・右が白（x = 10 から）
        var pixels = new byte[20 * 6 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte v = (i / 4) % 20 < 10 ? (byte)0 : (byte)255;
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (v, v, v, 255);
        }
        var image = ImageBuffer.Create(20, 6, pixels);

        TestBuffers.AssertSameImage(image, Apply(image, 1));
        TestBuffers.AssertSameImage(image, Apply(image, 3));
    }

    [Fact]
    public void PixelScale_DividesRadius_AndRounds()
    {
        var image = TestBuffers.Distinct(30, 20);

        // 1 ÷ 4 = 0.25 → 0: 何もしない
        Assert.Same(image, Apply(image, 1, pixelScale: 4));
        // 3 ÷ 2 = 1.5 → 2（0.5 は 0 から遠い方へ）
        TestBuffers.AssertSameImage(Apply(image, 2), Apply(image, 3, pixelScale: 2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(10)] // 画像より大きい
    public void MatchesBruteForceMedian(int radius)
    {
        var image = TestBuffers.Distinct(17, 13); // 半透明を含む

        var result = Apply(image, radius);

        Assert.Equal(BruteForce(image, radius), result.Pixels);
    }

    [Fact]
    public void RandomImage_MatchesBruteForceMedian()
    {
        var pixels = new byte[40 * 30 * 4];
        new Random(16_3).NextBytes(pixels);
        var image = ImageBuffer.Create(40, 30, pixels);

        Assert.Equal(BruteForce(image, 3), Apply(image, 3).Pixels);
    }

    [Fact]
    public void Opacity_AndInput_DoNotChange()
    {
        var image = TestBuffers.Distinct(30, 20);
        var before = image.Pixels.ToArray();

        Assert.False(Apply(image, 2).IsOpaque);
        Assert.Equal(before, image.Pixels);
        Assert.True(Apply(TestBuffers.DistinctOpaque(5, 5), 2).IsOpaque);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void InvalidPixelScale_Throws(double pixelScale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Apply(TestBuffers.Distinct(4, 4), 1, pixelScale));
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), Radius(1), new FilterContext(1, cts.Token)));
    }
}
