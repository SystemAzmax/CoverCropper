using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「シャープ」（設計書 F-06）。アンシャープマスク: v' = v + 量 ÷ 100 × (v − ぼかした v)。アルファは変えない。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>ぼかした画像は <see cref="BlurFilter"/> で作る（半径は PixelScale で割って使い、透明な部分の色がにじまず、対象の端は端の画素を外へ延ばす）。</item>
/// <item>|v − ぼかした v| がしきい値以下のチャンネルは変えない。</item>
/// <item>計算は整数で行い（100 倍した値）、1 回だけ四捨五入して 0〜255 に収める。</item>
/// </list>
/// </remarks>
public sealed class SharpenFilter : IImageFilter
{
    public const string FilterId = "sharpen";
    public const string AmountKey = "amount";
    public const string RadiusKey = "radius";
    public const string ThresholdKey = "threshold";

    /// <summary>値を確かめるのに使う記述（範囲と既定値だけを使い、名前は使わない）</summary>
    private static readonly ParameterDescriptor[] Descriptors = CreateDescriptors();

    /// <summary>パラメーターの記述を作る。名前と選択肢は、作ったときの表示言語のもの（webDeza 設計書 F-16）</summary>
    private static ParameterDescriptor[] CreateDescriptors() =>
    [
        new(AmountKey, Strings.Filter_Sharpen_Amount, ParameterKind.Integer, 0, Min: 0, Max: 300, Unit: "%"),
        new(RadiusKey, Strings.Filter_Sharpen_Radius, ParameterKind.Number, 1.0, Min: 0.1, Max: 20, Step: 0.1, Unit: "px"),
        new(ThresholdKey, Strings.Filter_Sharpen_Threshold, ParameterKind.Integer, 0, Min: 0, Max: 255),
    ];

    private readonly BlurFilter _blur = new();

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Sharpen;

    /// <summary>パラメーターの記述（フィルターを作ったときの表示言語の名前）</summary>
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = CreateDescriptors();

    public bool IsIdentity(ParameterValues values) => Read(values).Amount == 0;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        var (amount, radius, threshold) = Read(values);
        if (amount == 0) return source;

        var blurred = _blur.Apply(source, ParameterValues.Empty.With(BlurFilter.RadiusKey, radius), context);
        if (ReferenceEquals(blurred, source)) return source;

        byte[] src = source.Pixels, soft = blurred.Pixels;
        var dst = new byte[src.Length];
        int stride = source.Width * 4;

        Parallel.For(0, source.Height, new ParallelOptions { CancellationToken = cancellationToken }, y =>
        {
            int end = (y + 1) * stride;
            for (int i = y * stride; i < end; i += 4)
            {
                dst[i] = Sharpen(src[i], soft[i], amount, threshold);
                dst[i + 1] = Sharpen(src[i + 1], soft[i + 1], amount, threshold);
                dst[i + 2] = Sharpen(src[i + 2], soft[i + 2], amount, threshold);
                dst[i + 3] = src[i + 3]; // アルファは変えない
            }
        });

        return ImageBuffer.Create(source.Width, source.Height, dst, source.IsOpaque);
    }

    /// <summary>1 チャンネル分。差がしきい値以下なら変えない。100 倍した値で計算し、四捨五入して 0〜255 に収める</summary>
    private static byte Sharpen(byte value, byte blurred, int amount, int threshold)
    {
        int difference = value - blurred;
        if (Math.Abs(difference) <= threshold) return value;

        int value100 = 100 * value + amount * difference;
        if (value100 <= 0) return 0;
        return (byte)Math.Min(255, (2 * value100 + 100) / 200);
    }

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸める）</summary>
    private static (int Amount, double Radius, int Threshold) Read(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = values.Normalize(Descriptors);
        return (normalized.Get<int>(AmountKey), normalized.Get<double>(RadiusKey), normalized.Get<int>(ThresholdKey));
    }
}
