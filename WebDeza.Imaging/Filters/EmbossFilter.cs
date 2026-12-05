using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「エンボス」（設計書 F-06）。Y（グレイスケールと同じ）に、左上から光を当てた 3×3 の重み
/// （上の段 1・1・0、中の段 1・0・−1、下の段 0・−1・−1）をかけて 128 を足し、0〜255 に収めて R・G・B にする
/// （128 を中心にした灰色の浮き彫り）。アルファは変えない。パラメーターは無い（メニューからすぐにかける）。
/// </summary>
public sealed class EmbossFilter : IImageFilter
{
    public const string FilterId = "emboss";

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Emboss;

    public IReadOnlyList<ParameterDescriptor> Parameters => [];

    public bool IsIdentity(ParameterValues values) => false;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        return LumaKernel.Apply(source, new LightFromTopLeft(), context.CancellationToken);
    }

    private readonly struct LightFromTopLeft : ILumaKernel
    {
        public byte Compute(int topLeft, int top, int topRight, int left, int center, int right, int bottomLeft, int bottom, int bottomRight)
            => (byte)Math.Clamp(topLeft + top + left - right - bottom - bottomRight + 128, 0, 255);
    }
}
