using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「ノイズ除去」（設計書 F-06）。メディアン: 一辺 2 × 半径 + 1 の正方形の中の中央値を、R・G・B ごとに求める。
/// アルファは変えない。対象の端は、端の画素を外へ延ばしたものとして計算する。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>半径は PixelScale で割って四捨五入して使う（0 になったら何もしない）。</item>
/// <item>行ごとに、正方形を 1 画素ずつ右へずらしながら、チャンネルごとの 256 段のヒストグラムを、出る列と入る列の分だけ直す。
///   中央値も、前の画素の中央値から動かして求める（Huang の方法。1 画素あたり 2 × (2 × 半径 + 1) 回の更新で済む）。</item>
/// </list>
/// </remarks>
public sealed class DenoiseFilter : IImageFilter
{
    public const string FilterId = "denoise";
    public const string RadiusKey = "radius";

    /// <summary>半径の最大（px）</summary>
    public const int MaxRadius = 10;

    /// <summary>値を確かめるのに使う記述（範囲と既定値だけを使い、名前は使わない）</summary>
    private static readonly ParameterDescriptor[] Descriptors = CreateDescriptors();

    /// <summary>パラメーターの記述を作る。名前と選択肢は、作ったときの表示言語のもの（webDeza 設計書 F-16）</summary>
    private static ParameterDescriptor[] CreateDescriptors() =>
    [
        new(RadiusKey, Strings.Filter_Denoise_Radius, ParameterKind.Integer, 0, Min: 0, Max: MaxRadius, Unit: "px"),
    ];

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Denoise;

    /// <summary>パラメーターの記述（フィルターを作ったときの表示言語の名前）</summary>
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = CreateDescriptors();

    public bool IsIdentity(ParameterValues values) => ReadRadius(values) == 0;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!(context.PixelScale > 0) || double.IsInfinity(context.PixelScale))
            throw new ArgumentOutOfRangeException(nameof(context), context.PixelScale, "PixelScale は正の数にしてください。");

        int radius = (int)Math.Round(ReadRadius(values) / context.PixelScale, MidpointRounding.AwayFromZero);
        if (radius <= 0) return source;

        int width = source.Width, height = source.Height;
        byte[] src = source.Pixels;
        var dst = new byte[src.Length];

        Parallel.For(0, height, new ParallelOptions { CancellationToken = cancellationToken },
            () => new RowMedian(radius),
            (y, _, median) =>
            {
                median.Run(src, dst, width, height, y);
                return median;
            },
            _ => { });

        return ImageBuffer.Create(width, height, dst, source.IsOpaque);
    }

    /// <summary>1 行分の中央値を求める（スレッドごとに 1 つ使い回す）</summary>
    private sealed class RowMedian(int radius)
    {
        // チャンネルごとの 256 段のヒストグラム（B・G・R の順に並べる）
        private readonly int[] _histogram = new int[3 * 256];
        private readonly int[] _rows = new int[2 * radius + 1];
        private readonly int _half = (2 * radius + 1) * (2 * radius + 1) / 2;

        public void Run(byte[] src, byte[] dst, int width, int height, int y)
        {
            int[] histogram = _histogram;
            int[] rows = _rows;
            Array.Clear(histogram);
            for (int k = 0; k < rows.Length; k++) rows[k] = Math.Clamp(y - radius + k, 0, height - 1) * width * 4;

            // 中央値と、中央値より小さい値の個数（チャンネルごと）
            int median0 = 0, median1 = 0, median2 = 0, below0 = 0, below1 = 0, below2 = 0;

            for (int dx = -radius; dx <= radius; dx++)
            {
                int column = Math.Clamp(dx, 0, width - 1) * 4;
                foreach (int row in rows)
                {
                    int i = row + column;
                    histogram[src[i]]++;
                    histogram[256 + src[i + 1]]++;
                    histogram[512 + src[i + 2]]++;
                }
            }

            int outIndex = y * width * 4;
            for (int x = 0; x < width; x++, outIndex += 4)
            {
                if (x > 0)
                {
                    // 出る列を引き、入る列を足す。中央値より小さい値なら、その個数も直す
                    int leaving = Math.Max(x - 1 - radius, 0) * 4, entering = Math.Min(x + radius, width - 1) * 4;
                    foreach (int row in rows)
                    {
                        int i = row + leaving;
                        int v0 = src[i], v1 = src[i + 1], v2 = src[i + 2];
                        histogram[v0]--;
                        histogram[256 + v1]--;
                        histogram[512 + v2]--;
                        below0 -= (v0 - median0) >>> 31;
                        below1 -= (v1 - median1) >>> 31;
                        below2 -= (v2 - median2) >>> 31;

                        i = row + entering;
                        v0 = src[i]; v1 = src[i + 1]; v2 = src[i + 2];
                        histogram[v0]++;
                        histogram[256 + v1]++;
                        histogram[512 + v2]++;
                        below0 += (v0 - median0) >>> 31;
                        below1 += (v1 - median1) >>> 31;
                        below2 += (v2 - median2) >>> 31;
                    }
                }

                dst[outIndex] = (byte)Settle(histogram, 0, ref median0, ref below0);
                dst[outIndex + 1] = (byte)Settle(histogram, 256, ref median1, ref below1);
                dst[outIndex + 2] = (byte)Settle(histogram, 512, ref median2, ref below2);
                dst[outIndex + 3] = src[outIndex + 3]; // アルファは変えない
            }
        }

        /// <summary>中央値を、小さい方からちょうど半分の所まで動かして返す</summary>
        private int Settle(int[] histogram, int offset, ref int median, ref int below)
        {
            while (below > _half)
            {
                median--;
                below -= histogram[offset + median];
            }
            while (below + histogram[offset + median] <= _half)
            {
                below += histogram[offset + median];
                median++;
            }
            return median;
        }
    }

    private static int ReadRadius(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Normalize(Descriptors).Get<int>(RadiusKey);
    }
}
