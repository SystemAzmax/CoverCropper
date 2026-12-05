using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WebDeza.UiTests.Infrastructure;

/// <summary>テスト画像の黄色い矢印の向き</summary>
public enum ArrowDirection { None, Up, Right, Down, Left }

/// <summary>画素（Bgra32）。画面のキャプチャと、保存したファイルを比べるのに使う</summary>
public sealed class Pixels(int width, int height, byte[] bgra)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Bgra { get; } = bgra;

    /// <summary>画面の矩形（物理ピクセル）を取り込む。1 回に約 0.5 秒かかるので、比べる前の絵は先に取っておく</summary>
    public static Pixels CaptureScreen(Rectangle r)
    {
        Dpi.EnsureThread();
        using var bitmap = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size);
        var data = bitmap.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var px = new byte[r.Width * r.Height * 4];
            for (int y = 0; y < r.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, px, y * r.Width * 4, r.Width * 4);
            return new Pixels(r.Width, r.Height, px);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>明るさの平均（R・G・B の平均を、すべての画素で平均したもの。0〜255）</summary>
    public double Brightness()
    {
        long sum = 0;
        for (int i = 0; i < Bgra.Length; i += 4) sum += Bgra[i] + Bgra[i + 1] + Bgra[i + 2];
        return sum / 3.0 / Math.Max(1, Bgra.Length / 4);
    }

    /// <summary>画像ファイルの画素をそのまま読む（EXIF の向きは使わない）</summary>
    public static Pixels Load(string path) => StaThread.Run(() =>
    {
        using var fs = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var converted = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        var px = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(px, converted.PixelWidth * 4, 0);
        return new Pixels(converted.PixelWidth, converted.PixelHeight, px);
    });

    /// <summary>画像ファイルの大きさ（画素は読まない。大きな画像のため）</summary>
    public static Size ImageSize(string path) => StaThread.Run(() =>
    {
        using var fs = File.OpenRead(path);
        var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        return new Size(frame.PixelWidth, frame.PixelHeight);
    });

    /// <summary>画像ファイルの EXIF の向き（1〜8。無ければ 1）</summary>
    public static int ExifOrientation(string path) => StaThread.Run(() =>
    {
        using var fs = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        const string query = "/app1/ifd/{ushort=274}";
        try
        {
            return decoder.Frames[0].Metadata is BitmapMetadata m && m.ContainsQuery(query) ? Convert.ToInt32(m.GetQuery(query)) : 1;
        }
        catch (NotSupportedException)
        {
            // メタデータを読めない形式
            return 1;
        }
    });

    /// <summary>PNG で書く（失敗したときに見るため）</summary>
    public void SavePng(string path) => StaThread.Run(() =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var source = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, Bgra, Width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var fs = File.Create(path);
        encoder.Save(fs);
    });

    /// <summary>縮小した色の格子（大きさの違う絵を比べるため）</summary>
    public double[] Thumb(int gridWidth = 48, int gridHeight = 36)
    {
        var sum = new double[gridWidth * gridHeight * 3];
        var count = new int[gridWidth * gridHeight];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int k = y * gridHeight / Height * gridWidth + x * gridWidth / Width;
                int i = (y * Width + x) * 4;
                sum[k * 3] += Bgra[i];
                sum[k * 3 + 1] += Bgra[i + 1];
                sum[k * 3 + 2] += Bgra[i + 2];
                count[k]++;
            }
        for (int k = 0; k < count.Length; k++)
            for (int j = 0; j < 3; j++) sum[k * 3 + j] /= Math.Max(1, count[k]);
        return sum;
    }

    /// <summary>縮小した絵どうしの、色の差の平均（0〜255）</summary>
    public static double ThumbDiff(Pixels a, Pixels b) => a.Thumb().Zip(b.Thumb(), (x, y) => Math.Abs(x - y)).Average();

    /// <summary>画素ごとの色の差の平均（0〜255。アルファは比べない）。大きさが違えば、縮小して比べる（ThumbDiff）</summary>
    public static double PixelDiff(Pixels a, Pixels b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return ThumbDiff(a, b);
        long sum = 0;
        for (int i = 0; i < a.Bgra.Length; i += 4)
            sum += Math.Abs(a.Bgra[i] - b.Bgra[i]) + Math.Abs(a.Bgra[i + 1] - b.Bgra[i + 1]) + Math.Abs(a.Bgra[i + 2] - b.Bgra[i + 2]);
        return a.Width * a.Height == 0 ? 0 : sum / (3.0 * a.Width * a.Height);
    }

    /// <summary>
    /// 2 枚の左上をそろえ、重なる所（縁の margin を除く）を、b を ±maxShift px ずらしながら比べ、いちばん小さい色の差の平均（0〜255）。
    /// 画面の 2 つの領域を比べるとき、1 px 未満の位置の違いで描き方が少し変わるため。速さのため 2 px おきに比べる
    /// </summary>
    public static double ShiftedDiff(Pixels a, Pixels b, int maxShift = 2)
    {
        int margin = maxShift;
        int w = Math.Min(a.Width, b.Width) - margin, h = Math.Min(a.Height, b.Height) - margin;
        double best = double.MaxValue;
        for (int dy = -maxShift; dy <= maxShift; dy++)
            for (int dx = -maxShift; dx <= maxShift; dx++)
            {
                long sum = 0, n = 0;
                for (int y = margin; y < h; y += 2)
                    for (int x = margin; x < w; x += 2)
                    {
                        int i = (y * a.Width + x) * 4, j = ((y + dy) * b.Width + x + dx) * 4;
                        sum += Math.Abs(a.Bgra[i] - b.Bgra[j]) + Math.Abs(a.Bgra[i + 1] - b.Bgra[j + 1]) + Math.Abs(a.Bgra[i + 2] - b.Bgra[j + 2]);
                        n += 3;
                    }
                if (n > 0) best = Math.Min(best, (double)sum / n);
            }
        return best == double.MaxValue ? 0 : best;
    }

    /// <summary>一部を切り出した絵（範囲は絵の中に切り詰める）</summary>
    public Pixels Crop(int x, int y, int width, int height)
    {
        int x0 = Math.Clamp(x, 0, Width), y0 = Math.Clamp(y, 0, Height);
        int w = Math.Clamp(x + width, 0, Width) - x0, h = Math.Clamp(y + height, 0, Height) - y0;
        var o = new byte[w * h * 4];
        for (int row = 0; row < h; row++) Buffer.BlockCopy(Bgra, ((y0 + row) * Width + x0) * 4, o, row * w * 4, w * 4);
        return new Pixels(w, h, o);
    }

    /// <summary>1 つの画素の色</summary>
    public (byte R, byte G, byte B, byte A) At(int x, int y)
    {
        int i = (y * Width + x) * 4;
        return (Bgra[i + 2], Bgra[i + 1], Bgra[i], Bgra[i + 3]);
    }

    /// <summary>不透明でない（アルファが 255 未満の）画素の数</summary>
    public int TransparentCount()
    {
        int n = 0;
        for (int i = 3; i < Bgra.Length; i += 4)
            if (Bgra[i] < 255) n++;
        return n;
    }

    /// <summary>黄色い画素（テスト画像の矢印）の重心（0〜1 の割合）。無ければ null</summary>
    public (double X, double Y)? YellowCenter()
    {
        long sx = 0, sy = 0, n = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (IsYellow((y * Width + x) * 4))
                {
                    sx += x;
                    sy += y;
                    n++;
                }
        return n < 20 ? null : ((double)sx / n / Width, (double)sy / n / Height);
    }

    private bool IsYellow(int i) => Bgra[i + 2] > 210 && Bgra[i + 1] > 210 && Bgra[i] < 70;

    /// <summary>左右を反転した絵</summary>
    public Pixels MirrorHorizontal()
    {
        var o = new byte[Bgra.Length];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                Buffer.BlockCopy(Bgra, (y * Width + x) * 4, o, (y * Width + (Width - 1 - x)) * 4, 4);
        return new Pixels(Width, Height, o);
    }

    /// <summary>上下を反転した絵</summary>
    public Pixels MirrorVertical()
    {
        var o = new byte[Bgra.Length];
        for (int y = 0; y < Height; y++) Buffer.BlockCopy(Bgra, y * Width * 4, o, (Height - 1 - y) * Width * 4, Width * 4);
        return new Pixels(Width, Height, o);
    }

    /// <summary>右に 90° 回した絵（幅と高さが入れ替わる）</summary>
    public Pixels RotateRight()
    {
        int w = Height, h = Width;
        var o = new byte[Bgra.Length];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                Buffer.BlockCopy(Bgra, (y * Width + x) * 4, o, (x * w + (w - 1 - y)) * 4, 4);
        return new Pixels(w, h, o);
    }

    /// <summary>同じ大きさの 2 枚の、範囲 [x0, x1)×[y0, y1) の中の色の差の平均（0〜255。範囲は絵の中に切り詰める）</summary>
    public static double RegionDiff(Pixels a, Pixels b, int x0, int y0, int x1, int y1)
    {
        if (a.Width != b.Width || a.Height != b.Height) throw new ArgumentException("大きさが違う");
        long sum = 0, n = 0;
        for (int y = Math.Max(0, y0); y < Math.Min(a.Height, y1); y++)
            for (int x = Math.Max(0, x0); x < Math.Min(a.Width, x1); x++)
            {
                int i = (y * a.Width + x) * 4;
                sum += Math.Abs(a.Bgra[i] - b.Bgra[i]) + Math.Abs(a.Bgra[i + 1] - b.Bgra[i + 1]) + Math.Abs(a.Bgra[i + 2] - b.Bgra[i + 2]);
                n += 3;
            }
        return n == 0 ? 0 : (double)sum / n;
    }

    /// <summary>彩度の平均（画素ごとの RGB の最大と最小の差。白黒なら 0）</summary>
    public double Chroma()
    {
        long sum = 0;
        for (int i = 0; i < Bgra.Length; i += 4)
            sum += Math.Max(Bgra[i], Math.Max(Bgra[i + 1], Bgra[i + 2])) - Math.Min(Bgra[i], Math.Min(Bgra[i + 1], Bgra[i + 2]));
        return Bgra.Length == 0 ? 0 : (double)sum / (Bgra.Length / 4);
    }

    /// <summary>
    /// キャンバスのキャプチャの中の、画像が描かれている範囲。背景（縁から inset px 内側を 1 周した画素で、いちばん多い色）と
    /// 色が違う画素が 1 割以上ある列と行の範囲にする（選択範囲の枠などの細い線は、1 割に届かないので数えない）。画像が無ければ null
    /// </summary>
    public Rectangle? ContentBounds(int inset = 2)
    {
        var perimeter = new List<int>();
        for (int x = inset; x < Width - inset; x++) { perimeter.Add(ColorAt(x, inset)); perimeter.Add(ColorAt(x, Height - 1 - inset)); }
        for (int y = inset; y < Height - inset; y++) { perimeter.Add(ColorAt(inset, y)); perimeter.Add(ColorAt(Width - 1 - inset, y)); }
        if (perimeter.Count == 0) return null;
        int background = perimeter.GroupBy(c => c).MaxBy(g => g.Count())!.Key;

        var columns = new int[Width];
        var rows = new int[Height];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (IsNear(ColorAt(x, y), background)) continue;
                columns[x]++;
                rows[y]++;
            }
        int left = Array.FindIndex(columns, n => n >= Height / 10), right = Array.FindLastIndex(columns, n => n >= Height / 10);
        int top = Array.FindIndex(rows, n => n >= Width / 10), bottom = Array.FindLastIndex(rows, n => n >= Width / 10);
        return left < 0 || top < 0 ? null : new Rectangle(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>
    /// 画像（imageWidth × imageHeight）が content の範囲に描かれているとき、画像の矩形 imageRect が当たる範囲（キャプチャの座標。
    /// 端は内側に丸める）
    /// </summary>
    public static Rectangle MapImageRect(Rectangle content, int imageWidth, int imageHeight, Rectangle imageRect)
    {
        double sx = (double)content.Width / imageWidth, sy = (double)content.Height / imageHeight;
        int x0 = content.X + (int)Math.Ceiling(imageRect.Left * sx), y0 = content.Y + (int)Math.Ceiling(imageRect.Top * sy);
        int x1 = content.X + (int)Math.Floor(imageRect.Right * sx), y1 = content.Y + (int)Math.Floor(imageRect.Bottom * sy);
        return new Rectangle(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>同じ大きさの 2 枚の、範囲 r の外（r を margin px 広げた範囲の外）の色の差の平均（0〜255）</summary>
    public static double OutsideDiff(Pixels a, Pixels b, Rectangle r, int margin = 0)
    {
        if (a.Width != b.Width || a.Height != b.Height) throw new ArgumentException("大きさが違う");
        var excluded = Rectangle.Inflate(r, margin, margin);
        long sum = 0, n = 0;
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
            {
                if (excluded.Contains(x, y)) continue;
                int i = (y * a.Width + x) * 4;
                sum += Math.Abs(a.Bgra[i] - b.Bgra[i]) + Math.Abs(a.Bgra[i + 1] - b.Bgra[i + 1]) + Math.Abs(a.Bgra[i + 2] - b.Bgra[i + 2]);
                n += 3;
            }
        return n == 0 ? 0 : (double)sum / n;
    }

    /// <summary>同じ大きさの 2 枚の、範囲 r の中の、a と「b を反転した色（255 − v）」との差の平均（0〜255。a が b のネガポジ反転なら 0 に近い）</summary>
    public static double InvertedDiff(Pixels a, Pixels b, Rectangle r)
    {
        if (a.Width != b.Width || a.Height != b.Height) throw new ArgumentException("大きさが違う");
        long sum = 0, n = 0;
        for (int y = Math.Max(0, r.Top); y < Math.Min(a.Height, r.Bottom); y++)
            for (int x = Math.Max(0, r.Left); x < Math.Min(a.Width, r.Right); x++)
            {
                int i = (y * a.Width + x) * 4;
                for (int c = 0; c < 3; c++) sum += Math.Abs(a.Bgra[i + c] - (255 - b.Bgra[i + c]));
                n += 3;
            }
        return n == 0 ? 0 : (double)sum / n;
    }

    /// <summary>範囲 r の中の色のばらつき（B・G・R それぞれの 最大 − 最小 のうち、いちばん大きいもの。単色なら 0）</summary>
    public int Spread(Rectangle r)
    {
        int spread = 0;
        for (int c = 0; c < 3; c++)
        {
            int min = 255, max = 0;
            for (int y = Math.Max(0, r.Top); y < Math.Min(Height, r.Bottom); y++)
                for (int x = Math.Max(0, r.Left); x < Math.Min(Width, r.Right); x++)
                {
                    int v = Bgra[(y * Width + x) * 4 + c];
                    min = Math.Min(min, v);
                    max = Math.Max(max, v);
                }
            spread = Math.Max(spread, max - min);
        }
        return spread;
    }

    /// <summary>(x, y) の B・G・R を 1 つの値にしたもの</summary>
    private int ColorAt(int x, int y)
    {
        int i = (y * Width + x) * 4;
        return Bgra[i] | Bgra[i + 1] << 8 | Bgra[i + 2] << 16;
    }

    /// <summary>2 つの色（ColorAt の値）が、B・G・R それぞれ 3 以内の差か</summary>
    private static bool IsNear(int a, int b)
        => Math.Abs((a & 0xFF) - (b & 0xFF)) <= 3 && Math.Abs((a >> 8 & 0xFF) - (b >> 8 & 0xFF)) <= 3
            && Math.Abs((a >> 16 & 0xFF) - (b >> 16 & 0xFF)) <= 3;

    /// <summary>その色（BGR がそれぞれ tolerance 未満の差）の画素の数</summary>
    public int CountColor(byte r, byte g, byte b, int tolerance = 10)
    {
        int n = 0;
        for (int i = 0; i < Bgra.Length; i += 4)
            if (Math.Abs(Bgra[i] - b) < tolerance && Math.Abs(Bgra[i + 1] - g) < tolerance && Math.Abs(Bgra[i + 2] - r) < tolerance) n++;
        return n;
    }

    /// <summary>黄色い三角（テスト画像の矢印）の向き。とがった側は画素が少ない</summary>
    public ArrowDirection Arrow(out string detail)
    {
        var points = new List<(int X, int Y)>();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (IsYellow((y * Width + x) * 4)) points.Add((x, y));
            }
        if (points.Count < 20)
        {
            detail = "黄色が無い";
            return ArrowDirection.None;
        }

        // 離れた所の黄色っぽい画素を除くため、範囲は 2%〜98% の位置で決める
        var xs = points.Select(p => p.X).Order().ToList();
        var ys = points.Select(p => p.Y).Order().ToList();
        int minX = xs[xs.Count * 2 / 100], maxX = xs[xs.Count * 98 / 100];
        int minY = ys[ys.Count * 2 / 100], maxY = ys[ys.Count * 98 / 100];
        points = points.Where(p => p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY).ToList();
        double bw = maxX - minX + 1, bh = maxY - minY + 1;
        int top = points.Count(p => p.Y < minY + bh * 0.3), bottom = points.Count(p => p.Y > maxY - bh * 0.3);
        int left = points.Count(p => p.X < minX + bw * 0.3), right = points.Count(p => p.X > maxX - bw * 0.3);
        double cx = points.Average(p => p.X) / Width, cy = points.Average(p => p.Y) / Height;
        detail = $"重心 ({cx:F2}, {cy:F2}) 上 {top} 下 {bottom} 左 {left} 右 {right}";

        bool balancedX = Math.Abs(left - right) < (left + right) * 0.35;
        bool balancedY = Math.Abs(top - bottom) < (top + bottom) * 0.35;
        if (top * 1.5 < bottom && balancedX) return ArrowDirection.Up;
        if (bottom * 1.5 < top && balancedX) return ArrowDirection.Down;
        if (right * 1.5 < left && balancedY) return ArrowDirection.Right;
        if (left * 1.5 < right && balancedY) return ArrowDirection.Left;
        return ArrowDirection.None;
    }
}
