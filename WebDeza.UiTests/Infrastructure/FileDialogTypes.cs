namespace WebDeza.UiTests.Infrastructure;

/// <summary>
/// ファイルのダイアログの「種類」の項目の文字（例: 「JPEG (*.jpg;*.jpeg)」）から、拡張子の並びを取り出す。
/// Windows は、項目の名前の後ろに拡張子の一覧を付け足し、長いと「...」で切って表示する（「画像ファイル (*.jpg;*.png;*.he...)」）
/// </summary>
public static class FileDialogTypes
{
    /// <summary>
    /// 括弧の中の拡張子の並び（出てくる順）と、「...」で切られていたか。
    /// 切られていたときは、最後の拡張子は途中で切れているかもしれないので含めない。括弧が無ければ空
    /// </summary>
    public static (IReadOnlyList<string> Patterns, bool Truncated) Parse(string text)
    {
        int open = text.IndexOf('(');
        if (open < 0) return ([], false);

        // 最初の括弧の中だけを読む（Windows が後ろに拡張子の一覧を付け足していても）。
        // 切られたときは「(*.jpg;*.he...)」のように、「...」の後に閉じ括弧が付く。閉じ括弧が無いときは最後まで
        string inner = text[(open + 1)..];
        int close = inner.IndexOf(')');
        if (close >= 0) inner = inner[..close];
        inner = inner.TrimEnd();

        bool truncated = false;
        foreach (var ellipsis in new[] { "...", "…" })
        {
            if (inner.EndsWith(ellipsis, StringComparison.Ordinal))
            {
                inner = inner[..^ellipsis.Length];
                truncated = true;
                break;
            }
        }

        var patterns = inner.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (truncated && patterns.Count > 0) patterns.RemoveAt(patterns.Count - 1);
        return (patterns, truncated);
    }
}
