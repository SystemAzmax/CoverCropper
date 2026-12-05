using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Resources;

namespace WebDeza.Imaging.Filters;

/// <summary>
/// 標準フィルター「ネガポジ反転」（設計書 F-06）。R・G・B のそれぞれを 255 − v にする。アルファは変えない。2 回かけると元に戻る。
/// </summary>
/// <remarks>
/// パラメーターは無い（Parameters が空）。パラメーターの無いフィルターは、編集パネルを通さず、メニューからすぐにかける。
/// IsIdentity は常に false を返す。
/// </remarks>
public sealed class InvertFilter : IImageFilter
{
    public const string FilterId = "invert";

    public string Id => FilterId;

    /// <summary>表示名（フィルターを作ったときの表示言語。webDeza 設計書 F-16）</summary>
    public string DisplayName { get; } = Strings.Filter_Invert;

    public IReadOnlyList<ParameterDescriptor> Parameters => [];

    public bool IsIdentity(ParameterValues values) => false;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        int width = source.Width, height = source.Height;
        byte[] src = source.Pixels;
        var dst = new byte[src.Length];
        var options = new ParallelOptions { CancellationToken = cancellationToken };

        // 1 画素（B・G・R・A）を 1 つの値として、B・G・R の 3 バイトだけを反転する
        Parallel.For(0, height, options, y =>
        {
            var from = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(src.AsSpan(y * width * 4, width * 4));
            var to = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(dst.AsSpan(y * width * 4, width * 4));
            for (int x = 0; x < from.Length; x++) to[x] = from[x] ^ 0x00FFFFFFu;
        });

        return ImageBuffer.Create(width, height, dst, isOpaque: source.IsOpaque);
    }
}
