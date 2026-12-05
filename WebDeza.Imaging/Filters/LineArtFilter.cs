using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「CG原画調変換」（設計書 F-06）。エッジ抽出をかけてからネガポジ反転したもの:
/// Y（グレイスケールと同じ）の 3×3 の Sobel の強さ（エッジ抽出と同じ値）を 255 から引き、R・G・B にする
/// （白地に、輪郭の強さに応じた濃さの線）。アルファは変えない。パラメーターは無い（メニューからすぐにかける）。
/// </summary>
public sealed class LineArtFilter : IImageFilter
{
    public const string FilterId = "line-art";

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_LineArt;

    public IReadOnlyList<ParameterDescriptor> Parameters => [];

    public bool IsIdentity(ParameterValues values) => false;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        return LumaKernel.Apply(source, new InvertedSobel(), context.CancellationToken);
    }

    private readonly struct InvertedSobel : ILumaKernel
    {
        public byte Compute(int topLeft, int top, int topRight, int left, int center, int right, int bottomLeft, int bottom, int bottomRight)
            => (byte)(255 - new EdgeDetectFilter.Sobel().Compute(topLeft, top, topRight, left, center, right, bottomLeft, bottom, bottomRight));
    }
}
