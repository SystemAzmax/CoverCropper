using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「モザイク」（設計書 F-06）。対象を左上から正方形のブロックに区切り、ブロックごとに中の画素の平均の色で塗る。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>右端・下端の半端なブロックは、そのブロックの中の画素だけで平均する（渡された画像の外の画素は使わない）。</item>
/// <item>平均は乗算済みアルファで計算し（透明な部分の色がにじまない）、アルファも平均する。
///   色 = Σ(色 × アルファ) ÷ Σアルファ、アルファ = Σアルファ ÷ 画素数 を、それぞれ四捨五入（0.5 は 0 から遠い方へ）する。
///   整数のまま計算するので、丸めの誤差は無い。</item>
/// <item>ブロックの大きさはフル解像度の画像の px。PixelScale で割って使い、左上から k 番目のブロックの境目を
///   k × 大きさ ÷ PixelScale の四捨五入の位置にする。割った値が 1 以下なら何もしない。</item>
/// </list>
/// </remarks>
public sealed class MosaicFilter : IImageFilter
{
    public const string FilterId = "mosaic";
    public const string SizeKey = "size";

    /// <summary>ブロックの大きさの最大（px）</summary>
    public const int MaxSize = 200;

    /// <summary>値を確かめるのに使う記述（範囲と既定値だけを使い、名前は使わない）</summary>
    private static readonly ParameterDescriptor[] Descriptors = CreateDescriptors();

    /// <summary>パラメーターの記述を作る。名前と選択肢は、作ったときの表示言語のもの（webDeza 設計書 F-16）</summary>
    private static ParameterDescriptor[] CreateDescriptors() =>
    [
        new(SizeKey, Strings.Filter_Mosaic_Size, ParameterKind.Integer, 1, Min: 1, Max: MaxSize, Unit: "px"),
    ];

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Mosaic;

    /// <summary>パラメーターの記述（フィルターを作ったときの表示言語の名前）</summary>
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = CreateDescriptors();

    public bool IsIdentity(ParameterValues values) => ReadSize(values) <= 1;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!(context.PixelScale > 0) || double.IsInfinity(context.PixelScale))
            throw new ArgumentOutOfRangeException(nameof(context), context.PixelScale, "PixelScale は正の数にしてください。");

        int size = ReadSize(values);
        if (size / context.PixelScale <= 1) return source;

        int width = source.Width, height = source.Height;
        int[] columnStarts = Boundaries(width, size, context.PixelScale);
        int[] rowStarts = Boundaries(height, size, context.PixelScale);
        int[] blockOfX = BlockIndexes(width, columnStarts);
        int blockColumns = columnStarts.Length - 1;

        byte[] src = source.Pixels;
        var dst = new byte[src.Length];
        var options = new ParallelOptions { CancellationToken = cancellationToken };

        // ブロックの行ごとに、1 行ずつ読んで、ブロックの列ごとの合計に足す（メモリを行の順に読むため）
        Parallel.For(0, rowStarts.Length - 1, options,
            () => new long[blockColumns * 5],
            (blockRow, _, sums) =>
            {
                Array.Clear(sums);
                int y0 = rowStarts[blockRow], y1 = rowStarts[blockRow + 1];

                for (int y = y0; y < y1; y++)
                {
                    int i = y * width * 4;
                    for (int x = 0; x < width; x++, i += 4)
                    {
                        long alpha = src[i + 3];
                        int s = blockOfX[x] * 5;
                        sums[s] += src[i] * alpha;
                        sums[s + 1] += src[i + 1] * alpha;
                        sums[s + 2] += src[i + 2] * alpha;
                        sums[s + 3] += alpha;
                        sums[s + 4]++;
                    }
                }

                // ブロックごとの平均の色（B・G・R・A）を 1 つの値にしておき、行ごとに書く
                var colors = new uint[blockColumns];
                for (int b = 0; b < blockColumns; b++)
                {
                    int s = b * 5;
                    long alphaSum = sums[s + 3], count = sums[s + 4];
                    if (alphaSum == 0) continue; // すべて透明なら、透明な黒
                    uint blue = RoundDivide(sums[s], alphaSum);
                    uint green = RoundDivide(sums[s + 1], alphaSum);
                    uint red = RoundDivide(sums[s + 2], alphaSum);
                    uint alpha = RoundDivide(alphaSum, count);
                    colors[b] = alpha == 0 ? 0 : blue | green << 8 | red << 16 | alpha << 24;
                }

                for (int y = y0; y < y1; y++)
                {
                    var row = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(dst.AsSpan(y * width * 4, width * 4));
                    for (int x = 0; x < width; x++) row[x] = colors[blockOfX[x]];
                }
                return sums;
            },
            _ => { });

        // 不透明な画像は不透明のまま。透過のある画像は、平均でアルファが 255 にそろうこともあるので数え直す
        return ImageBuffer.Create(width, height, dst, isOpaque: source.IsOpaque ? true : null);
    }

    /// <summary>
    /// 長さ length を、大きさ size ÷ pixelScale のブロックに区切ったときの境目（先頭は 0、最後は length）。
    /// k 番目の境目は k × size ÷ pixelScale の四捨五入の位置（size ÷ pixelScale ＞ 1 なら、境目は必ず増えていく）
    /// </summary>
    private static int[] Boundaries(int length, int size, double pixelScale)
    {
        var starts = new List<int> { 0 };
        for (int k = 1; ; k++)
        {
            double position = Math.Round((double)k * size / pixelScale, MidpointRounding.AwayFromZero);
            if (position >= length) break;
            starts.Add((int)position);
        }
        starts.Add(length);
        return starts.ToArray();
    }

    /// <summary>位置 x が、何番目のブロックに入るか</summary>
    private static int[] BlockIndexes(int length, int[] starts)
    {
        var indexes = new int[length];
        for (int b = 0; b + 1 < starts.Length; b++)
            Array.Fill(indexes, b, starts[b], starts[b + 1] - starts[b]);
        return indexes;
    }

    /// <summary>正の整数の割り算を四捨五入する（0.5 は 0 から遠い方へ）。結果は 0〜255 に収まる</summary>
    private static uint RoundDivide(long numerator, long denominator)
        => (uint)Math.Min((2 * numerator + denominator) / (2 * denominator), 255);

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸める）</summary>
    private static int ReadSize(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Normalize(Descriptors).Get<int>(SizeKey);
    }
}
