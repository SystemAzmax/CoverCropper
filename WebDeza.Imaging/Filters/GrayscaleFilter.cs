using System.Runtime.InteropServices;
using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「グレイスケール」（設計書 F-06）。Y = 0.299R + 0.587G + 0.114B を四捨五入して、R・G・B をすべて Y にする。
/// アルファは変えない。パラメーターは無い（メニューからすぐにかける）。
/// </summary>
/// <remarks>
/// Y は 1000 倍した整数（299R + 587G + 114B）で計算し、丸めの誤差が出ないようにする（0.5 は 0 から遠い方へ）。
/// </remarks>
public sealed class GrayscaleFilter : IImageFilter
{
    public const string FilterId = "grayscale";

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Grayscale;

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
                uint gray = (uint)RoundThousandths(Luma1000(p));
                to[x] = gray | gray << 8 | gray << 16 | (p & 0xFF000000u);
            }
        });

        return ImageBuffer.Create(width, source.Height, dst, isOpaque: source.IsOpaque);
    }

    /// <summary>B・G・R・A の 1 画素の Y を 1000 倍した整数（299R + 587G + 114B。0〜255000）</summary>
    internal static int Luma1000(uint bgra)
        => 114 * (int)(bgra & 0xFF) + 587 * (int)(bgra >> 8 & 0xFF) + 299 * (int)(bgra >> 16 & 0xFF);

    /// <summary>1000 倍した正の値を四捨五入（0.5 は 0 から遠い方へ）して元の大きさに戻す</summary>
    internal static int RoundThousandths(int value1000) => (2 * value1000 + 1000) / 2000;
}
