namespace WebDeza.Imaging.Filters;

/// <summary>
/// 256 段の表（LUT）で R・G・B の値を置き換えるフィルターの共通部分（明度・コントラスト調整、ガンマ・レベル補正）。
/// アルファは変えない。
/// </summary>
internal static class ToneTable
{
    /// <summary>表を 0〜255 の各値に当てはめて作る（関数は実数を返し、ここで 1 回だけ四捨五入して 0〜255 に収める）</summary>
    public static byte[] Build(Func<double, double> map)
    {
        var table = new byte[256];
        for (int v = 0; v < 256; v++) table[v] = ToByte(map(v));
        return table;
    }

    /// <summary>R・G・B を表で置き換えた新しい画像を返す（アルファと、不透明かどうかは変えない）</summary>
    public static ImageBuffer Apply(ImageBuffer source, byte[] table, CancellationToken cancellationToken)
    {
        byte[] src = source.Pixels;
        var dst = new byte[src.Length];
        int stride = source.Width * 4;

        Parallel.For(0, source.Height, new ParallelOptions { CancellationToken = cancellationToken }, y =>
        {
            int end = (y + 1) * stride;
            for (int i = y * stride; i < end; i += 4)
            {
                dst[i] = table[src[i]];
                dst[i + 1] = table[src[i + 1]];
                dst[i + 2] = table[src[i + 2]];
                dst[i + 3] = src[i + 3];
            }
        });

        return ImageBuffer.Create(source.Width, source.Height, dst, source.IsOpaque);
    }

    /// <summary>四捨五入（0.5 は 0 から遠い方へ）して 0〜255 に収める</summary>
    public static byte ToByte(double value)
        => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
}
