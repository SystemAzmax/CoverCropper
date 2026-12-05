using System.Runtime.InteropServices;
using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「セピア調」（設計書 F-06）。グレイスケールと同じ Y（丸める前の実数）から、
/// R = Y、G = 0.9Y、B = 0.7Y をそれぞれ四捨五入する（白は (255, 230, 179) のクリーム色になり、白飛びしない）。
/// アルファは変えない。パラメーターは無い（メニューからすぐにかける）。
/// </summary>
/// <remarks>
/// 0.9・0.7 は仮の値（実装計画書 15-1 で、利用者が実際の画像で見て決める）。
/// 計算は整数で行う（Y を 1000 倍した値に、割合を 10 倍した整数を掛ける）。実数で掛けると、白の G が 229.4999… になって
/// 229 に丸まるなど、ちょうど 0.5 の所で結果がぶれるため。
/// </remarks>
public sealed class SepiaFilter : IImageFilter
{
    public const string FilterId = "sepia";

    /// <summary>G の割合（10 倍した整数。9 なら 0.9）</summary>
    private const int GreenTenths = 9;

    /// <summary>B の割合（10 倍した整数。7 なら 0.7）</summary>
    private const int BlueTenths = 7;

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Sepia;

    public IReadOnlyList<ParameterDescriptor> Parameters => [];

    public bool IsIdentity(ParameterValues values) => false;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        int width = source.Width;
        byte[] src = source.Pixels;
        var dst = new byte[src.Length];
        Parallel.For(0, source.Height, new ParallelOptions { CancellationToken = context.CancellationToken }, y =>
        {
            var from = MemoryMarshal.Cast<byte, uint>(src.AsSpan(y * width * 4, width * 4));
            var to = MemoryMarshal.Cast<byte, uint>(dst.AsSpan(y * width * 4, width * 4));
            for (int x = 0; x < from.Length; x++)
            {
                uint p = from[x];
                int luma1000 = GrayscaleFilter.Luma1000(p);
                uint red = (uint)GrayscaleFilter.RoundThousandths(luma1000);
                uint green = (uint)RoundTenThousandths(luma1000 * GreenTenths);
                uint blue = (uint)RoundTenThousandths(luma1000 * BlueTenths);
                to[x] = blue | green << 8 | red << 16 | (p & 0xFF000000u);
            }
        });

        return ImageBuffer.Create(width, source.Height, dst, isOpaque: source.IsOpaque);
    }

    /// <summary>10000 倍した正の値を四捨五入（0.5 は 0 から遠い方へ）して元の大きさに戻す</summary>
    private static int RoundTenThousandths(int value10000) => (2 * value10000 + 10000) / 20000;
}
