using System.Runtime.InteropServices;

namespace WebDeza.Imaging.Filters;

/// <summary>3×3 の近傍の Y から、1 画素の値（0〜255）を求める計算</summary>
internal interface ILumaKernel
{
    /// <summary>近傍の Y（上の段の左・中・右、中の段、下の段の順。c が求める画素）から値を求める</summary>
    byte Compute(int topLeft, int top, int topRight, int left, int center, int right, int bottomLeft, int bottom, int bottomRight);
}

/// <summary>
/// Y（グレイスケールと同じ。四捨五入した整数）の 3×3 の近傍から値を求め、R・G・B をその値にする（エッジ抽出・エンボス）。
/// 対象の端は、端の画素を外へ延ばしたものとして計算する。アルファは変えない。
/// </summary>
internal static class LumaKernel
{
    public static ImageBuffer Apply<TKernel>(ImageBuffer source, TKernel kernel, CancellationToken cancellationToken)
        where TKernel : struct, ILumaKernel
    {
        int width = source.Width, height = source.Height;
        byte[] src = source.Pixels;
        var options = new ParallelOptions { CancellationToken = cancellationToken };

        var luma = new int[width * height];
        Parallel.For(0, height, options, y =>
        {
            var row = MemoryMarshal.Cast<byte, uint>(src.AsSpan(y * width * 4, width * 4));
            for (int x = 0; x < width; x++)
                luma[y * width + x] = GrayscaleFilter.RoundThousandths(GrayscaleFilter.Luma1000(row[x]));
        });

        var dst = new byte[src.Length];
        Parallel.For(0, height, options, y =>
        {
            int up = Math.Max(y - 1, 0) * width, mid = y * width, down = Math.Min(y + 1, height - 1) * width;
            for (int x = 0; x < width; x++)
            {
                int l = Math.Max(x - 1, 0), r = Math.Min(x + 1, width - 1);
                byte value = kernel.Compute(
                    luma[up + l], luma[up + x], luma[up + r],
                    luma[mid + l], luma[mid + x], luma[mid + r],
                    luma[down + l], luma[down + x], luma[down + r]);
                int i = (mid + x) * 4;
                dst[i] = dst[i + 1] = dst[i + 2] = value;
                dst[i + 3] = src[i + 3];
            }
        });

        return ImageBuffer.Create(width, height, dst, source.IsOpaque);
    }
}
