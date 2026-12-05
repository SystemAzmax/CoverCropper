using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「エッジ抽出」（設計書 F-06）。Y（グレイスケールと同じ）に 3×3 の Sobel をかけ、
/// √(Gx² + Gy²) ÷ 4 を四捨五入して 0〜255 に収め、R・G・B にする（黒地に白い線）。アルファは変えない。
/// パラメーターは無い（メニューからすぐにかける）。
/// </summary>
public sealed class EdgeDetectFilter : IImageFilter
{
    public const string FilterId = "edges";

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Edges;

    public IReadOnlyList<ParameterDescriptor> Parameters => [];

    public bool IsIdentity(ParameterValues values) => false;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        return LumaKernel.Apply(source, new Sobel(), context.CancellationToken);
    }

    /// <summary>Sobel の強さ（CG原画調変換でも使う）</summary>
    internal readonly struct Sobel : ILumaKernel
    {
        public byte Compute(int topLeft, int top, int topRight, int left, int center, int right, int bottomLeft, int bottom, int bottomRight)
        {
            int gx = (topRight + 2 * right + bottomRight) - (topLeft + 2 * left + bottomLeft);
            int gy = (bottomLeft + 2 * bottom + bottomRight) - (topLeft + 2 * top + topRight);
            double magnitude = Math.Sqrt(gx * gx + gy * gy) / 4;
            return ToneTable.ToByte(magnitude);
        }
    }
}
