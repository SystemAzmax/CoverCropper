using System.Globalization;
using System.Text;

namespace WebDeza.ViewModels;

/// <summary>
/// ステータスバーの倍率の入力欄に入れた文字を、倍率（%）にする（設計書 F-03。実装計画書 Q24 ④）
/// </summary>
public static class ZoomPercentParser
{
    private const NumberStyles Styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite
        | NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    /// <summary>
    /// 文字を倍率（%）にする。「150」「150%」「6.5」のように書く。全角の数字・小数点・「％」でもよい。
    /// 範囲の外（0 以下を含む）は [min, max] に収める。数値として読めなければ false（入力欄は元の値に戻す）
    /// </summary>
    /// <param name="text">入力欄の文字</param>
    /// <param name="min">ズームできる最小の倍率（%）</param>
    /// <param name="max">ズームできる最大の倍率（%）</param>
    /// <param name="percent">読めたときは、範囲に収めた倍率（%）。読めなければ 0</param>
    public static bool TryParse(string? text, double min, double max, out double percent)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min);
        percent = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        // 全角の数字・記号を半角にする（「１５０％」→「150%」）
        string s = text.Normalize(NormalizationForm.FormKC).Trim();
        if (s.EndsWith('%')) s = s[..^1];
        if (!double.TryParse(s, Styles, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value)) return false;

        percent = Math.Clamp(value, min, max);
        return true;
    }
}
