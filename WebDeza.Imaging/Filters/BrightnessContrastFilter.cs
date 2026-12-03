using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「明度・コントラスト調整」（設計書 F-06）。アルファは変えない。
/// </summary>
/// <remarks>
/// 明度: p = 明度 ÷ 100。p ＞ 0 なら v' = v + (255 − v) × p（白に近づける）、p ＜ 0 なら v' = v × (1 + p)（黒に近づける）。
/// コントラスト: v' = (v − 127.5) × k + 127.5、k = 2^(コントラスト ÷ 100)（基本補正と同じ式）。
/// 明度、コントラストの順に実数のまま続けて計算し、1 回だけ四捨五入して 0〜255 に収めた 256 段の表（LUT）にする。
/// </remarks>
public sealed class BrightnessContrastFilter : IImageFilter
{
    public const string FilterId = "brightness-contrast";
    public const string BrightnessKey = "brightness";
    public const string ContrastKey = "contrast";

    private static readonly ParameterDescriptor[] Descriptors =
    {
        new(BrightnessKey, "明度", ParameterKind.Integer, 0, Min: -100, Max: 100),
        new(ContrastKey, "コントラスト", ParameterKind.Integer, 0, Min: -100, Max: 100),
    };

    public string Id => FilterId;

    public string DisplayName => "明度・コントラスト調整";

    public IReadOnlyList<ParameterDescriptor> Parameters => Descriptors;

    public bool IsIdentity(ParameterValues values)
    {
        var (brightness, contrast) = Read(values);
        return brightness == 0 && contrast == 0;
    }

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        var (brightness, contrast) = Read(values);
        if (brightness == 0 && contrast == 0) return source;

        return ToneTable.Apply(source, BuildTable(brightness, contrast), context.CancellationToken);
    }

    /// <summary>明度とコントラストをまとめた 256 段の表（実数のまま続けて計算し、最後に 1 回だけ丸める）</summary>
    internal static byte[] BuildTable(int brightness, int contrast)
    {
        double p = brightness / 100.0;
        double k = Math.Pow(2, contrast / 100.0);
        return ToneTable.Build(v =>
        {
            double value = p > 0 ? v + (255 - v) * p : v * (1 + p);
            return (value - 127.5) * k + 127.5;
        });
    }

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸める）</summary>
    private static (int Brightness, int Contrast) Read(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = values.Normalize(Descriptors);
        return (normalized.Get<int>(BrightnessKey), normalized.Get<int>(ContrastKey));
    }
}
