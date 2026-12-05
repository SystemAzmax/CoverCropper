namespace WebDeza.ViewModels;

/// <summary>
/// ステータスバーの倍率のスライダーの、位置と倍率の換算（設計書 F-03。実装計画書 Q24 ③）。
/// 位置は 0（最小の倍率）〜 1（最大の倍率）で、目盛りは対数（同じ幅を動かすと、同じ割合で倍率が変わる）
/// </summary>
public static class ZoomSlider
{
    /// <summary>倍率（%）をスライダーの位置（0〜1）にする。範囲の外は端にする。範囲が無い（最大が最小以下）ときは 0</summary>
    /// <param name="percent">倍率（%）</param>
    /// <param name="min">ズームできる最小の倍率（%）</param>
    /// <param name="max">ズームできる最大の倍率（%）</param>
    public static double ToPosition(double percent, double min, double max)
    {
        if (!HasRange(min, max) || !double.IsFinite(percent) || percent <= min) return 0;
        if (percent >= max) return 1;
        return Math.Log(percent / min) / Math.Log(max / min);
    }

    /// <summary>スライダーの位置（0〜1）を倍率（%）にする。範囲の外は端にする。範囲が無いときは min</summary>
    /// <param name="position">スライダーの位置（0〜1）</param>
    /// <param name="min">ズームできる最小の倍率（%）</param>
    /// <param name="max">ズームできる最大の倍率（%）</param>
    public static double ToPercent(double position, double min, double max)
    {
        if (!HasRange(min, max) || !double.IsFinite(position) || position <= 0) return min;
        if (position >= 1) return max;
        return min * Math.Pow(max / min, position);
    }

    private static bool HasRange(double min, double max)
        => double.IsFinite(min) && double.IsFinite(max) && min > 0 && max > min;
}
