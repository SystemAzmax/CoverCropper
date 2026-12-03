using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Tests;

public class InvertFilterTests
{
    private readonly InvertFilter _filter = new();

    private ImageBuffer Invert(ImageBuffer image)
        => _filter.Apply(image, ParameterValues.Empty, FilterContext.ForExport());

    [Fact]
    public void Descriptor_MatchesDesign()
    {
        Assert.Equal("invert", _filter.Id);
        Assert.Equal("ネガポジ反転", _filter.DisplayName);
        Assert.Empty(_filter.Parameters);
    }

    // ---------------------------------------------------------------- E41

    [Fact]
    public void ColorsBecome255Minus_AndAlphaDoesNotChange()
    {
        // 半透明を含む画像
        var image = TestBuffers.Distinct(40, 30);

        var result = Invert(image);

        Assert.Equal((40, 30), (result.Width, result.Height));
        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            Assert.Equal(255 - image.Pixels[i], result.Pixels[i]);
            Assert.Equal(255 - image.Pixels[i + 1], result.Pixels[i + 1]);
            Assert.Equal(255 - image.Pixels[i + 2], result.Pixels[i + 2]);
            Assert.Equal(image.Pixels[i + 3], result.Pixels[i + 3]);
        }
        Assert.False(result.IsOpaque);
    }

    [Fact]
    public void ExampleColors()
    {
        // 黒 → 白、白 → 黒、(B, G, R) = (0x99, 0x66, 0x33) → (0x66, 0x99, 0xCC)。透明な画素もアルファは 0 のまま
        var pixels = new byte[] { 0, 0, 0, 255, 255, 255, 255, 255, 0x99, 0x66, 0x33, 128, 10, 20, 30, 0 };
        var result = Invert(ImageBuffer.Create(4, 1, pixels));

        Assert.Equal(new byte[] { 255, 255, 255, 255, 0, 0, 0, 255, 0x66, 0x99, 0xCC, 128, 245, 235, 225, 0 }, result.Pixels);
    }

    [Fact]
    public void TwiceIsOriginal_AndInputDoesNotChange()
    {
        var image = TestBuffers.Distinct(37, 23);
        var before = image.Pixels.ToArray();

        var twice = Invert(Invert(image));

        TestBuffers.AssertSameImage(image, twice);
        Assert.Equal(before, image.Pixels);
    }

    [Fact]
    public void OpaqueImage_StaysOpaque()
    {
        var result = Invert(TestBuffers.DistinctOpaque(10, 10));

        Assert.True(result.IsOpaque);
    }

    [Fact]
    public void IsIdentity_IsAlwaysFalse()
    {
        Assert.False(_filter.IsIdentity(ParameterValues.Empty));
        Assert.False(_filter.IsIdentity(ParameterValues.Empty.With("any", 1)));
    }

    [Fact]
    public void PixelScale_DoesNotMatter()
    {
        var image = TestBuffers.Distinct(8, 6);

        var preview = _filter.Apply(image, ParameterValues.Empty, new FilterContext(3, CancellationToken.None));

        TestBuffers.AssertSameImage(Invert(image), preview);
    }

    [Fact]
    public void Canceled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            _filter.Apply(TestBuffers.Distinct(8, 8), ParameterValues.Empty, new FilterContext(1, cts.Token)));
    }
}
