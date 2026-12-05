using System.Runtime.InteropServices;
using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「色相・彩度調整」（設計書 F-06）。アルファは変えない。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>色相: HSL に変換して色相だけを回し、RGB に戻す（HSL の彩度と輝度は変えない。つまり各画素の最大と最小の値は変わらない）。</item>
/// <item>彩度: 色相を回した後の値から Y = 0.299R + 0.587G + 0.114B を求め、C' = Y + (C − Y) × (1 + 彩度 ÷ 100)（C は R・G・B のそれぞれ）。
///   −100 でグレイスケールと同じになる。</item>
/// <item>色相、彩度の順に実数のまま続けて計算し、1 回だけ四捨五入して 0〜255 に収める。</item>
/// <item>色相を回さない画素（色相が 0、または灰色）は、彩度の計算を整数で行う（Y を 1000 倍した整数を使う）。
///   実数で計算すると、ちょうど 0.5 の所で結果がぶれ、彩度 −100 がグレイスケールと 1 違う色が出るため。</item>
/// </list>
/// </remarks>
public sealed class HueSaturationFilter : IImageFilter
{
    public const string FilterId = "hue-saturation";
    public const string HueKey = "hue";
    public const string SaturationKey = "saturation";

    /// <summary>値を確かめるのに使う記述（範囲と既定値だけを使い、名前は使わない）</summary>
    private static readonly ParameterDescriptor[] Descriptors = CreateDescriptors();

    /// <summary>パラメーターの記述を作る。名前と選択肢は、作ったときの表示言語のもの（webDeza 設計書 F-16）</summary>
    private static ParameterDescriptor[] CreateDescriptors() =>
    [
        new(HueKey, Strings.Filter_HueSaturation_Hue, ParameterKind.Integer, 0, Min: -180, Max: 180, Unit: "°"),
        new(SaturationKey, Strings.Filter_HueSaturation_Saturation, ParameterKind.Integer, 0, Min: -100, Max: 100),
    ];

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_HueSaturation;

    /// <summary>パラメーターの記述（フィルターを作ったときの表示言語の名前）</summary>
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = CreateDescriptors();

    public bool IsIdentity(ParameterValues values)
    {
        var (hue, saturation) = Read(values);
        return hue == 0 && saturation == 0;
    }

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        var (hue, saturation) = Read(values);
        if (hue == 0 && saturation == 0) return source;

        double hueSectors = hue / 60.0; // 色相の回転（60° を 1 とする）
        double factor = 1 + saturation / 100.0;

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
                int b = (int)(p & 0xFF), g = (int)(p >> 8 & 0xFF), r = (int)(p >> 16 & 0xFF);

                uint rgb = hue != 0 && !(r == g && g == b)
                    ? RotateThenSaturate(r, g, b, hueSectors, factor)
                    : SaturateExactly(r, g, b, saturation);
                to[x] = rgb | (p & 0xFF000000u);
            }
        });

        return ImageBuffer.Create(width, source.Height, dst, isOpaque: source.IsOpaque);
    }

    /// <summary>色相を回し、続けて彩度を変える（実数のまま計算し、最後に 1 回だけ丸める）。結果は 0x00RRGGBB</summary>
    private static uint RotateThenSaturate(int r, int g, int b, double hueSectors, double factor)
    {
        int max = Math.Max(r, Math.Max(g, b));
        int min = Math.Min(r, Math.Min(g, b));
        double chroma = max - min;

        // 色相（0〜6。60° を 1 とする）
        double h = max == r ? (g - b) / chroma
            : max == g ? (b - r) / chroma + 2
            : (r - g) / chroma + 4;
        h += hueSectors;
        h %= 6;
        if (h < 0) h += 6;

        // 最大と最小を保ったまま、色相に合わせて中間の値を決める（HSL の彩度と輝度は変わらない）
        double middle = chroma * (1 - Math.Abs(h % 2 - 1));
        var (rr, gg, bb) = (int)h switch
        {
            0 => (chroma, middle, 0.0),
            1 => (middle, chroma, 0.0),
            2 => (0.0, chroma, middle),
            3 => (0.0, middle, chroma),
            4 => (middle, 0.0, chroma),
            _ => (chroma, 0.0, middle),
        };
        rr += min;
        gg += min;
        bb += min;

        if (factor != 1)
        {
            double luma = 0.299 * rr + 0.587 * gg + 0.114 * bb;
            rr = luma + (rr - luma) * factor;
            gg = luma + (gg - luma) * factor;
            bb = luma + (bb - luma) * factor;
        }

        return ToneTable.ToByte(bb) | (uint)ToneTable.ToByte(gg) << 8 | (uint)ToneTable.ToByte(rr) << 16;
    }

    /// <summary>彩度だけを変える（整数で計算し、正しく四捨五入する）。結果は 0x00RRGGBB</summary>
    private static uint SaturateExactly(int r, int g, int b, int saturation)
    {
        // C' = Y + (C − Y) × (100 + s) ÷ 100 = (C × (100 + s) − Y × s) ÷ 100。Y を 1000 倍した整数で、10 万倍の値を求める
        int luma1000 = 299 * r + 587 * g + 114 * b;
        return Round(b) | Round(g) << 8 | Round(r) << 16;

        uint Round(int c)
        {
            long value100000 = 1000L * c * (100 + saturation) - (long)luma1000 * saturation;
            if (value100000 <= 0) return 0;
            return (uint)Math.Min(255, (2 * value100000 + 100000) / 200000);
        }
    }

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸める）</summary>
    private static (int Hue, int Saturation) Read(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = values.Normalize(Descriptors);
        return (normalized.Get<int>(HueKey), normalized.Get<int>(SaturationKey));
    }
}
