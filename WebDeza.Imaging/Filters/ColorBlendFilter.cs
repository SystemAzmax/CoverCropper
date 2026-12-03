using System.Globalization;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「カラー合成」（設計書 F-06）。C' = C × (1 − a) + 色 × a、a = 不透明度 ÷ 100（C は R・G・B のそれぞれ）。
/// 四捨五入して 0〜255 に収める。アルファは変えない（透明な所は透明のまま）。
/// </summary>
/// <remarks>計算は整数で行う（100 倍した値）。0.5 ちょうどの所で、実数の誤差で結果がぶれないようにするため。</remarks>
public sealed class ColorBlendFilter : IImageFilter
{
    public const string FilterId = "color-blend";
    public const string ColorKey = "color";
    public const string OpacityKey = "opacity";

    private static readonly ParameterDescriptor[] Descriptors =
    {
        new(ColorKey, "合成する色", ParameterKind.Color, "#000000"),
        new(OpacityKey, "不透明度", ParameterKind.Integer, 0, Min: 0, Max: 100, Unit: "%"),
    };

    public string Id => FilterId;

    public string DisplayName => "カラー合成";

    public IReadOnlyList<ParameterDescriptor> Parameters => Descriptors;

    public bool IsIdentity(ParameterValues values) => Read(values).Opacity == 0;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        var (color, opacity) = Read(values);
        if (opacity == 0) return source;

        // 色の分（色 × 不透明度）を、B・G・R の順に先に求めておく
        int rgb = int.Parse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int blue = (rgb & 0xFF) * opacity, green = (rgb >> 8 & 0xFF) * opacity, red = (rgb >> 16 & 0xFF) * opacity;
        int keep = 100 - opacity;

        byte[] src = source.Pixels;
        var dst = new byte[src.Length];
        int stride = source.Width * 4;

        Parallel.For(0, source.Height, new ParallelOptions { CancellationToken = context.CancellationToken }, y =>
        {
            int end = (y + 1) * stride;
            for (int i = y * stride; i < end; i += 4)
            {
                dst[i] = Round(src[i] * keep + blue);
                dst[i + 1] = Round(src[i + 1] * keep + green);
                dst[i + 2] = Round(src[i + 2] * keep + red);
                dst[i + 3] = src[i + 3]; // アルファは変えない
            }
        });

        return ImageBuffer.Create(source.Width, source.Height, dst, source.IsOpaque);
    }

    /// <summary>100 倍した値（0〜25500）を四捨五入（0.5 は 0 から遠い方へ）して元の大きさに戻す</summary>
    private static byte Round(int value100) => (byte)((2 * value100 + 100) / 200);

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸め、読めない色は既定値にする）</summary>
    private static (string Color, int Opacity) Read(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = values.Normalize(Descriptors);
        return (normalized.Get<string>(ColorKey), normalized.Get<int>(OpacityKey));
    }
}
