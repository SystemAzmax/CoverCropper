using System.Globalization;
using System.Runtime.InteropServices;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「ラスタ効果」（設計書 F-06）。対象の上から y 行目を、dx = 振幅 × sin(2π × y ÷ 周期 + 開始位相) を
/// 四捨五入した px だけ右へずらす（負なら左）。ずらして空いた所は、余白の色（不透明）で塗るか、
/// 対象の反対側からはみ出した画素を回り込ませる。アルファも一緒にずらす。
/// </summary>
/// <remarks>周期と振幅は PixelScale で割って使い、y は渡された画像（プレビューでは表示用画像）の行で数える。</remarks>
public sealed class RasterFilter : IImageFilter
{
    public const string FilterId = "raster";
    public const string PeriodKey = "period";
    public const string AmplitudeKey = "amplitude";
    public const string PhaseKey = "phase";
    public const string MarginKey = "margin";
    public const string MarginColorKey = "marginColor";

    /// <summary>余白の処理: 指定色で塗る</summary>
    public const string FillMargin = "fill";

    /// <summary>余白の処理: 反対側に回り込む</summary>
    public const string WrapMargin = "wrap";

    private static readonly ParameterDescriptor[] Descriptors =
    {
        new(PeriodKey, "周期", ParameterKind.Integer, 100, Min: 2, Max: 1000, Unit: "px"),
        new(AmplitudeKey, "振幅", ParameterKind.Integer, 0, Min: 0, Max: 500, Unit: "px"),
        new(PhaseKey, "開始位相", ParameterKind.Integer, 0, Min: 0, Max: 360, Unit: "°"),
        new(MarginKey, "余白の処理", ParameterKind.Choice, FillMargin,
            Choices: new ChoiceItem[] { new(FillMargin, "指定色で塗る"), new(WrapMargin, "反対側に回り込む") }),
        new(MarginColorKey, "余白の色", ParameterKind.Color, "#000000"),
    };

    public string Id => FilterId;

    public string DisplayName => "ラスタ効果";

    public IReadOnlyList<ParameterDescriptor> Parameters => Descriptors;

    public bool IsIdentity(ParameterValues values) => Read(values).Amplitude == 0;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!(context.PixelScale > 0) || double.IsInfinity(context.PixelScale))
            throw new ArgumentOutOfRangeException(nameof(context), context.PixelScale, "PixelScale は正の数にしてください。");

        var raster = Read(values);
        if (raster.Amplitude == 0) return source;

        double period = raster.Period / context.PixelScale;
        double amplitude = raster.Amplitude / context.PixelScale;
        double phase = raster.Phase * Math.PI / 180;
        bool wrap = raster.Margin == WrapMargin;
        uint fill = 0xFF000000u | uint.Parse(raster.MarginColor.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        int width = source.Width;
        var src = source.Pixels;
        var dst = new byte[src.Length];

        Parallel.For(0, source.Height, new ParallelOptions { CancellationToken = cancellationToken }, y =>
        {
            int dx = (int)Math.Round(amplitude * Math.Sin(2 * Math.PI * y / period + phase), MidpointRounding.AwayFromZero);
            var from = MemoryMarshal.Cast<byte, uint>(src.AsSpan(y * width * 4, width * 4));
            var to = MemoryMarshal.Cast<byte, uint>(dst.AsSpan(y * width * 4, width * 4));
            for (int x = 0; x < width; x++)
            {
                int sx = x - dx;
                if ((uint)sx < (uint)width) to[x] = from[sx];
                else if (wrap) to[x] = from[(sx % width + width) % width];
                else to[x] = fill; // BGRA の uint では 0xAARRGGBB
            }
        });

        // 余白の色は不透明なので、元が不透明なら結果も不透明
        return ImageBuffer.Create(width, source.Height, dst, source.IsOpaque ? true : null);
    }

    /// <summary>値を記述に合わせて読む（無いキーは既定値、範囲外は範囲に丸め、選択肢に無い値・読めない色は既定値にする）</summary>
    private static (int Period, int Amplitude, int Phase, string Margin, string MarginColor) Read(ParameterValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = values.Normalize(Descriptors);
        return (normalized.Get<int>(PeriodKey), normalized.Get<int>(AmplitudeKey), normalized.Get<int>(PhaseKey),
            normalized.Get<string>(MarginKey), normalized.Get<string>(MarginColorKey));
    }
}
