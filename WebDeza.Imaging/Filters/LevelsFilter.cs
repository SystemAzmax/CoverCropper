using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「ガンマ・レベル補正」（設計書 F-06）。アルファは変えない。
/// </summary>
/// <remarks>
/// t = (v − 入力の黒) ÷ (入力の白 − 入力の黒) を 0〜1 に収め、v' = 255 × t^(1 ÷ ガンマ)（ガンマが 1 より大きいと明るくなる）。
/// 入力の黒 ≥ 入力の白のときは、白 = 黒 + 1 として計算する。
/// 1 回だけ四捨五入して 0〜255 に収めた 256 段の表（LUT）にする。
/// </remarks>
public sealed class LevelsFilter : IImageFilter
{
    public const string FilterId = "levels";
    public const string BlackKey = "black";
    public const string WhiteKey = "white";
    public const string GammaKey = "gamma";

    /// <summary>値を確かめるのに使う記述（範囲と既定値だけを使い、名前は使わない）</summary>
    private static readonly ParameterDescriptor[] Descriptors = CreateDescriptors();

    /// <summary>パラメーターの記述を作る。名前と選択肢は、作ったときの表示言語のもの（webDeza 設計書 F-16）</summary>
    private static ParameterDescriptor[] CreateDescriptors() =>
    [
        new(BlackKey, Strings.Filter_Levels_Black, ParameterKind.Integer, 0, Min: 0, Max: 254),
        new(WhiteKey, Strings.Filter_Levels_White, ParameterKind.Integer, 255, Min: 1, Max: 255),
        new(GammaKey, Strings.Filter_Levels_Gamma, ParameterKind.Number, 1.0, Min: 0.1, Max: 5.0, Step: 0.01),
    ];

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Levels;

    /// <summary>パラメーターの記述（フィルターを作ったときの表示言語の名前）</summary>
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = CreateDescriptors();

    public bool IsIdentity(ParameterValues values) => IsIdentity(Read(values));

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        var levels = Read(values);
        if (IsIdentity(levels)) return source;

        return ToneTable.Apply(source, BuildTable(levels.Black, levels.White, levels.Gamma), context.CancellationToken);
    }

    /// <summary>入力の黒・白とガンマから作る 256 段の表（最後に 1 回だけ丸める）</summary>
    internal static byte[] BuildTable(int black, int white, double gamma)
    {
        if (white <= black) white = black + 1;
        double range = white - black;
        double exponent = 1 / gamma;
        return ToneTable.Build(v => 255 * Math.Pow(Math.Clamp((v - black) / range, 0, 1), exponent));
    }

    private static bool IsIdentity((int Black, int White, double Gamma) levels)
        => levels.Black == 0 && levels.White == 255 && levels.Gamma == 1;

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸める）</summary>
    private static (int Black, int White, double Gamma) Read(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = values.Normalize(Descriptors);
        return (normalized.Get<int>(BlackKey), normalized.Get<int>(WhiteKey), normalized.Get<double>(GammaKey));
    }
}
