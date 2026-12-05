using System.Runtime.InteropServices;
using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「レンガ模様」（設計書 F-06。既定値で画像が変わるフィルター）。
/// 対象を左上からレンガの大きさで区切り、レンガごとに中の画素の平均の色で塗り（モザイクと同じ計算）、目地と明暗の線を描く。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>奇数段（上の段を 0 段目と数える）は、「1 段ごとにずらす」なら幅の半分だけ右へずらす（左端には半端なレンガができる）。</item>
/// <item>平均は乗算済みアルファで計算し、アルファも平均する。半端なレンガは中の画素だけで平均する。</item>
/// <item>レンガの右と下の 1 px を目地にし、明るい灰色（#C0C0C0）で塗る（アルファはそのレンガの平均。透明な所は透明のまま）。</item>
/// <item>立体的にするときは、目地を除くレンガの上と左の 1 px を白と半々に、下と右の 1 px を黒と半々に混ぜる
///   （上の段と下の段の線を先に決める。右上の角は明るく、左下の角は暗くなる）。</item>
/// <item>幅と高さは PixelScale で割り、境目はモザイクと同じく k × 大きさ ÷ PixelScale（ずらす段は、それに大きさ ÷ 2 を足した位置）の
///   四捨五入の位置にする。割った値が 2 より小さいときは 2 にする（目地のほかに 1 px は残す）。目地と明暗の線は、表示用画像でも 1 px。</item>
/// <item>目地の色・幅と、明暗の混ぜ方は仮の値（実装計画書 17-4 で、webデザイナーの結果と見比べて決める）。</item>
/// </list>
/// </remarks>
public sealed class BrickFilter : IImageFilter
{
    public const string FilterId = "brick";
    public const string WidthKey = "width";
    public const string HeightKey = "height";
    public const string BevelKey = "bevel";
    public const string OffsetKey = "offset";

    /// <summary>目地の色（0x00RRGGBB）</summary>
    public const uint JointColor = 0xC0C0C0;

    /// <summary>PixelScale で割った後のレンガの大きさの最小（px）</summary>
    private const double MinBrickSize = 2;

    /// <summary>値を確かめるのに使う記述（範囲と既定値だけを使い、名前は使わない）</summary>
    private static readonly ParameterDescriptor[] Descriptors = CreateDescriptors();

    /// <summary>パラメーターの記述を作る。名前と選択肢は、作ったときの表示言語のもの（webDeza 設計書 F-16）</summary>
    private static ParameterDescriptor[] CreateDescriptors() =>
    [
        new(WidthKey, Strings.Filter_Brick_Width, ParameterKind.Integer, 18, Min: 4, Max: 200, Unit: "px"),
        new(HeightKey, Strings.Filter_Brick_Height, ParameterKind.Integer, 12, Min: 4, Max: 200, Unit: "px"),
        new(BevelKey, Strings.Filter_Brick_Bevel, ParameterKind.Boolean, true),
        new(OffsetKey, Strings.Filter_Brick_Offset, ParameterKind.Boolean, true),
    ];

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Brick;

    /// <summary>パラメーターの記述（フィルターを作ったときの表示言語の名前）</summary>
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = CreateDescriptors();

    /// <summary>どの値でも画像が変わる（既定値で画像が変わるフィルター）</summary>
    public bool IsIdentity(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return false;
    }

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!(context.PixelScale > 0) || double.IsInfinity(context.PixelScale))
            throw new ArgumentOutOfRangeException(nameof(context), context.PixelScale, "PixelScale は正の数にしてください。");

        var (brickWidth, brickHeight, bevel, offset) = Read(values);
        double width = Math.Max(brickWidth / context.PixelScale, MinBrickSize);
        double height = Math.Max(brickHeight / context.PixelScale, MinBrickSize);

        int imageWidth = source.Width, imageHeight = source.Height;
        int[] rowStarts = Boundaries(imageHeight, height, 0);
        var even = new Course(Boundaries(imageWidth, width, 0), imageWidth);
        var odd = offset ? new Course(Boundaries(imageWidth, width, width / 2), imageWidth) : even;
        int maxBricks = Math.Max(even.Count, odd.Count);

        byte[] src = source.Pixels;
        var dst = new byte[src.Length];

        Parallel.For(0, rowStarts.Length - 1, new ParallelOptions { CancellationToken = cancellationToken },
            () => new long[maxBricks * 5],
            (course, _, sums) =>
            {
                var bricks = course % 2 == 1 ? odd : even;
                int y0 = rowStarts[course], y1 = rowStarts[course + 1];
                Array.Clear(sums);

                // レンガごとの合計（乗算済みの B・G・R、アルファ、画素数）
                for (int y = y0; y < y1; y++)
                {
                    int i = y * imageWidth * 4;
                    for (int x = 0; x < imageWidth; x++, i += 4)
                    {
                        long alpha = src[i + 3];
                        int s = bricks.IndexOf[x] * 5;
                        sums[s] += src[i] * alpha;
                        sums[s + 1] += src[i + 1] * alpha;
                        sums[s + 2] += src[i + 2] * alpha;
                        sums[s + 3] += alpha;
                        sums[s + 4]++;
                    }
                }

                var colors = new uint[bricks.Count];
                for (int b = 0; b < bricks.Count; b++) colors[b] = Average(sums, b * 5);

                for (int y = y0; y < y1; y++)
                {
                    var row = MemoryMarshal.Cast<byte, uint>(dst.AsSpan(y * imageWidth * 4, imageWidth * 4));
                    for (int x = 0; x < imageWidth; x++)
                    {
                        int b = bricks.IndexOf[x];
                        int x0 = bricks.Starts[b], x1 = bricks.Starts[b + 1];
                        row[x] = Paint(colors[b], x, y, x0, x1 - 1, y0, y1 - 1, bevel);
                    }
                }
                return sums;
            },
            _ => { });

        // 目地と明暗の線のアルファは、そのレンガの平均と同じなので、不透明な画像は不透明のまま
        return ImageBuffer.Create(imageWidth, imageHeight, dst, isOpaque: source.IsOpaque ? true : null);
    }

    /// <summary>
    /// レンガの中の 1 画素の色。右端（xJoint）と下端（yJoint）の 1 px は目地。立体的にするときは、
    /// 目地を除く上と左の 1 px を白と半々に、下と右の 1 px を黒と半々に混ぜる（上の段と下の段を先に決める）
    /// </summary>
    private static uint Paint(uint color, int x, int y, int x0, int xJoint, int y0, int yJoint, bool bevel)
    {
        uint alpha = color & 0xFF000000u;
        if (alpha == 0) return 0; // 透明なレンガは、目地も透明な黒
        if (x == xJoint || y == yJoint) return alpha | JointColor;
        if (!bevel) return color;

        if (y == y0) return Mix(color, 255);
        if (y == yJoint - 1) return Mix(color, 0);
        if (x == x0) return Mix(color, 255);
        if (x == xJoint - 1) return Mix(color, 0);
        return color;
    }

    /// <summary>B・G・R を、それぞれ value と半々に混ぜる（四捨五入。0.5 は 0 から遠い方へ）。アルファはそのまま</summary>
    private static uint Mix(uint color, uint value)
    {
        uint result = color & 0xFF000000u;
        for (int shift = 0; shift < 24; shift += 8)
            result |= ((color >> shift & 0xFF) + value + 1) / 2 << shift;
        return result;
    }

    /// <summary>合計から平均の色（B・G・R・A を 1 つの値にしたもの）を求める。すべて透明なら透明な黒</summary>
    private static uint Average(long[] sums, int s)
    {
        long alphaSum = sums[s + 3], count = sums[s + 4];
        if (alphaSum == 0) return 0;
        uint alpha = RoundDivide(alphaSum, count);
        if (alpha == 0) return 0;
        return RoundDivide(sums[s], alphaSum) | RoundDivide(sums[s + 1], alphaSum) << 8
            | RoundDivide(sums[s + 2], alphaSum) << 16 | alpha << 24;
    }

    /// <summary>正の整数の割り算を四捨五入する（0.5 は 0 から遠い方へ）。結果は 0〜255 に収まる</summary>
    private static uint RoundDivide(long numerator, long denominator)
        => (uint)Math.Min((2 * numerator + denominator) / (2 * denominator), 255);

    /// <summary>
    /// 長さ length を、大きさ size のレンガに区切ったときの境目（先頭は 0、最後は length）。
    /// 境目は shift + k × size の四捨五入の位置（0 以下・前の境目以下・length 以上のものは使わない）
    /// </summary>
    private static int[] Boundaries(int length, double size, double shift)
    {
        var starts = new List<int> { 0 };
        for (int k = 0; ; k++)
        {
            double position = Math.Round(shift + k * size, MidpointRounding.AwayFromZero);
            if (position >= length) break;
            if (position > starts[^1]) starts.Add((int)position);
        }
        starts.Add(length);
        return starts.ToArray();
    }

    /// <summary>1 段分のレンガの並び: 境目と、位置 x が何番目のレンガに入るか</summary>
    private sealed class Course
    {
        public Course(int[] starts, int length)
        {
            Starts = starts;
            IndexOf = new int[length];
            for (int b = 0; b + 1 < starts.Length; b++)
                Array.Fill(IndexOf, b, starts[b], starts[b + 1] - starts[b]);
        }

        public int[] Starts { get; }

        public int[] IndexOf { get; }

        public int Count => Starts.Length - 1;
    }

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸める）</summary>
    private static (int Width, int Height, bool Bevel, bool Offset) Read(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = values.Normalize(Descriptors);
        return (normalized.Get<int>(WidthKey), normalized.Get<int>(HeightKey), normalized.Get<bool>(BevelKey), normalized.Get<bool>(OffsetKey));
    }
}
