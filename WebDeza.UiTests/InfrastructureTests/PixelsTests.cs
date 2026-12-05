using System.Windows.Media;
using System.Windows.Media.Imaging;
using WebDeza.UiTests.Infrastructure;

namespace WebDeza.UiTests.InfrastructureTests;

/// <summary>画素の比べ方（反転・回転・差・色の数・切り出し・透過・黄色の重心・EXIF の向き）</summary>
public class PixelsTests
{
    /// <summary>左半分が黒、右半分が白の 4×2</summary>
    private static Pixels HalfBlack()
    {
        var px = new byte[4 * 2 * 4];
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < 4; x++)
            {
                int i = (y * 4 + x) * 4;
                byte v = x < 2 ? (byte)0 : (byte)255;
                px[i] = px[i + 1] = px[i + 2] = v;
                px[i + 3] = 255;
            }
        return new Pixels(4, 2, px);
    }

    [Fact]
    public void MirrorHorizontal_SwapsLeftAndRight()
    {
        var mirrored = HalfBlack().MirrorHorizontal();

        Assert.Equal(255, mirrored.Bgra[0]);
        Assert.Equal(0, mirrored.Bgra[3 * 4]);
        Assert.Equal(0, Pixels.PixelDiff(HalfBlack(), mirrored.MirrorHorizontal()));
    }

    [Fact]
    public void PixelDiff_AveragesColorDifference()
    {
        var a = HalfBlack();

        Assert.Equal(0, Pixels.PixelDiff(a, HalfBlack()));
        Assert.Equal(255, Pixels.PixelDiff(a, a.MirrorHorizontal()));
    }

    /// <summary>3×2 で、画素ごとに違う値（B に番号）</summary>
    private static Pixels Numbered()
    {
        var px = new byte[3 * 2 * 4];
        for (int i = 0; i < 6; i++) px[i * 4] = (byte)(i + 1);
        return new Pixels(3, 2, px);
    }

    private static int[] Blue(Pixels p) => Enumerable.Range(0, p.Width * p.Height).Select(i => (int)p.Bgra[i * 4]).ToArray();

    [Fact]
    public void MirrorVertical_SwapsTopAndBottom()
    {
        // 1 2 3 / 4 5 6 → 4 5 6 / 1 2 3
        Assert.Equal([4, 5, 6, 1, 2, 3], Blue(Numbered().MirrorVertical()));
    }

    [Fact]
    public void RotateRight_TurnsClockwise()
    {
        // 1 2 3 / 4 5 6 を右に 90° → 4 1 / 5 2 / 6 3
        var r = Numbered().RotateRight();
        Assert.Equal((2, 3), (r.Width, r.Height));
        Assert.Equal([4, 1, 5, 2, 6, 3], Blue(r));
    }

    [Fact]
    public void RegionDiff_OnlyInsideRegion()
    {
        var a = HalfBlack();
        var b = a.MirrorHorizontal();

        Assert.Equal(255, Pixels.RegionDiff(a, b, 0, 0, 1, 2));
        Assert.Equal(255, Pixels.RegionDiff(a, b, 0, 0, 4, 2));
        Assert.Equal(0, Pixels.RegionDiff(a, a, 0, 0, 4, 2));
        // 範囲は絵の中に切り詰める
        Assert.Equal(255, Pixels.RegionDiff(a, b, -10, -10, 100, 100));
    }

    [Fact]
    public void Chroma_GrayIsZero()
    {
        Assert.Equal(0, HalfBlack().Chroma());
        var red = new Pixels(1, 1, [0, 0, 200, 255]);
        Assert.Equal(200, red.Chroma());
    }

    [Fact]
    public void Brightness_IsAverageOfAllChannelsAndPixels()
    {
        // BGRA: 黒と白 → 127.5。赤 (90, 0, 0) だけ → 30（実装計画書 25-3。テーマの見分けに使う）
        Assert.Equal(127.5, new Pixels(2, 1, [0, 0, 0, 255, 255, 255, 255, 255]).Brightness());
        Assert.Equal(30, new Pixels(1, 1, [0, 0, 90, 255]).Brightness());
    }

    [Fact]
    public void CountColor_CountsWithinTolerance()
    {
        var px = new byte[3 * 4];
        // BGRA: #3A96DD・少しずれた色・白
        px[0] = 0xDD; px[1] = 0x96; px[2] = 0x3A;
        px[4] = 0xDD - 5; px[5] = 0x96 + 5; px[6] = 0x3A;
        px[8] = px[9] = px[10] = 255;
        var p = new Pixels(3, 1, px);

        Assert.Equal(2, p.CountColor(0x3A, 0x96, 0xDD));
        Assert.Equal(1, p.CountColor(0x3A, 0x96, 0xDD, tolerance: 1));
    }

    [Fact]
    public void Crop_AndAt_ReadPartOfPicture()
    {
        // 1 2 3 / 4 5 6 の右下 2×1 → 5 6
        var part = Numbered().Crop(1, 1, 2, 1);
        Assert.Equal((2, 1), (part.Width, part.Height));
        Assert.Equal([5, 6], Blue(part));
        Assert.Equal(6, part.At(1, 0).B);
        // 範囲は絵の中に切り詰める
        Assert.Equal((3, 2), (Numbered().Crop(-5, -5, 100, 100).Width, Numbered().Crop(-5, -5, 100, 100).Height));
    }

    [Fact]
    public void TransparentCount_CountsAlphaBelow255()
    {
        // HalfBlack は不透明、Numbered はアルファが 0
        Assert.Equal(0, HalfBlack().TransparentCount());
        Assert.Equal(6, Numbered().TransparentCount());
    }

    [Fact]
    public void YellowCenter_IsCentroidOfYellowPixels()
    {
        // 10×10 の右上 5×5 が黄色
        var px = new byte[10 * 10 * 4];
        for (int y = 0; y < 5; y++)
            for (int x = 5; x < 10; x++)
            {
                int i = (y * 10 + x) * 4;
                px[i + 1] = px[i + 2] = 255;
                px[i + 3] = 255;
            }
        var center = new Pixels(10, 10, px).YellowCenter();
        Assert.NotNull(center);
        Assert.Equal(0.7, center.Value.X, 3);
        Assert.Equal(0.2, center.Value.Y, 3);
        Assert.Null(HalfBlack().YellowCenter());
    }

    [Fact]
    public void ShiftedDiff_IgnoresSmallOffset()
    {
        // 縦の縞（2 px ごとに黒と白）を 2 px ずらした絵は、ずらして比べれば差が 0（比べるのは 2 px おき）
        Pixels Stripes(int offset)
        {
            var px = new byte[40 * 20 * 4];
            for (int y = 0; y < 20; y++)
                for (int x = 0; x < 40; x++)
                {
                    int i = (y * 40 + x) * 4;
                    px[i] = px[i + 1] = px[i + 2] = (x + offset) % 4 < 2 ? (byte)0 : (byte)255;
                    px[i + 3] = 255;
                }
            return new Pixels(40, 20, px);
        }

        Assert.Equal(0, Pixels.ShiftedDiff(Stripes(0), Stripes(2)));
        Assert.True(Pixels.ShiftedDiff(Stripes(0), Stripes(2), maxShift: 0) > 100);
    }

    [Fact]
    public void ExifOrientation_ReadsTagOrOne()
    {
        using var temp = new TempFolder();
        string with6 = temp.Combine("o6.jpg"), without = temp.Combine("none.png");
        StaThread.Run(() =>
        {
            var source = BitmapSource.Create(4, 2, 96, 96, PixelFormats.Bgra32, null, new byte[4 * 2 * 4], 16);
            var metadata = new BitmapMetadata("jpg");
            metadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
            var jpeg = new JpegBitmapEncoder();
            jpeg.Frames.Add(BitmapFrame.Create(source, null, metadata, null));
            using (var fs = File.Create(with6)) jpeg.Save(fs);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(source));
            using (var fs = File.Create(without)) png.Save(fs);
        });

        Assert.Equal(6, Pixels.ExifOrientation(with6));
        Assert.Equal(1, Pixels.ExifOrientation(without));
        // 大きさは、画素を読まずに分かる（EXIF の向きでは入れ替えない）
        Assert.Equal(new Size(4, 2), Pixels.ImageSize(with6));
    }

    /// <summary>灰色 (128,128,128) の width × height に、rect の範囲だけ色の付いた模様（画素ごとに違う色）を描いたもの</summary>
    private static Pixels GrayWithContent(int width, int height, Rectangle rect)
    {
        var px = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                bool inside = rect.Contains(x, y);
                px[i] = inside ? (byte)(x * 7 % 200) : (byte)128;
                px[i + 1] = inside ? (byte)(y * 5 % 200) : (byte)128;
                px[i + 2] = inside ? (byte)230 : (byte)128;
                px[i + 3] = 255;
            }
        return new Pixels(width, height, px);
    }

    [Fact]
    public void ContentBounds_FindsDrawnImage_IgnoringSmallMarks()
    {
        var pixels = GrayWithContent(100, 80, new Rectangle(20, 10, 50, 40));
        // 画像の外の小さな印（縦横 5 px。列・行の 1 割に届かない）は数えない
        for (int y = 65; y < 70; y++)
            for (int x = 80; x < 85; x++) pixels.Bgra[(y * 100 + x) * 4] = 0;

        Assert.Equal(new Rectangle(20, 10, 50, 40), pixels.ContentBounds());
        Assert.Null(GrayWithContent(30, 20, Rectangle.Empty).ContentBounds());
    }

    [Theory]
    [InlineData(0, 0, 1200, 900, 100, 50, 600, 450)]      // 全体
    [InlineData(300, 180, 360, 240, 250, 140, 180, 120)]  // 半分の大きさで描いたときの一部
    [InlineData(1, 1, 3, 3, 101, 51, 1, 1)]               // 端は内側に丸める（0.5〜2 → 1〜2）
    public void MapImageRect_ScalesIntoContent(int x, int y, int w, int h, int ex, int ey, int ew, int eh)
    {
        var content = new Rectangle(100, 50, 600, 450); // 1200×900 を半分で描いた
        Assert.Equal(new Rectangle(ex, ey, ew, eh), Pixels.MapImageRect(content, 1200, 900, new Rectangle(x, y, w, h)));
    }

    [Fact]
    public void OutsideDiff_IgnoresRangeAndMargin()
    {
        var a = HalfBlack();
        var b = HalfBlack();
        b.Bgra[(0 * 4 + 1) * 4] = 255; // (1, 0) だけ変える

        Assert.Equal(0, Pixels.OutsideDiff(a, b, new Rectangle(1, 0, 1, 1)));
        Assert.Equal(0, Pixels.OutsideDiff(a, b, new Rectangle(0, 1, 1, 1), margin: 1)); // 広げた範囲に入る
        Assert.True(Pixels.OutsideDiff(a, b, new Rectangle(3, 1, 1, 1)) > 0);
    }

    [Fact]
    public void InvertedDiff_IsZeroForNegative()
    {
        var a = HalfBlack();
        var all = new Rectangle(0, 0, 4, 2);

        Assert.Equal(0, Pixels.InvertedDiff(a, a.MirrorHorizontal(), all)); // 黒と白を入れ替えたものは反転と同じ
        Assert.Equal(255, Pixels.InvertedDiff(a, a, all));
    }

    [Fact]
    public void Spread_IsZeroForSolidRange()
    {
        var a = HalfBlack();

        Assert.Equal(0, a.Spread(new Rectangle(0, 0, 2, 2)));
        Assert.Equal(255, a.Spread(new Rectangle(1, 0, 2, 2)));
    }
}
