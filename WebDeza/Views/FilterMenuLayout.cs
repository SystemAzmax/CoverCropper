using WebDeza.Imaging.Filters;

namespace WebDeza.Views;

/// <summary>
/// メニュー［フィルター］の 1 つの項目。登録されたフィルターの項目（Filter）か、
/// まだ作っていないフィルターの無効の項目（PlaceholderId。XAML に書いてある項目の ID）のどちらか
/// </summary>
public sealed record FilterMenuEntry
{
    private FilterMenuEntry(IImageFilter? filter, string? placeholderId)
    {
        Filter = filter;
        PlaceholderId = placeholderId;
    }

    /// <summary>登録されたフィルター（無効の項目のときは null）</summary>
    public IImageFilter? Filter { get; }

    /// <summary>無効の項目の ID（フィルターの項目のときは null）</summary>
    public string? PlaceholderId { get; }

    public static FilterMenuEntry ForFilter(IImageFilter filter)
        => new(filter ?? throw new ArgumentNullException(nameof(filter)), null);

    public static FilterMenuEntry ForPlaceholder(string placeholderId)
        => new(null, placeholderId ?? throw new ArgumentNullException(nameof(placeholderId)));
}

/// <summary>
/// メニュー［フィルター］の並べ方（設計書 F-06・4.3）。並び順はフィルター（エンジン）に持たせず、
/// 利用者が挙げたフィルターの順に XAML に並べた無効の項目（ID 付き）を元にする
/// </summary>
public static class FilterMenuLayout
{
    /// <summary>
    /// メニューの並びを作る。
    /// <list type="number">
    /// <item>先頭に、利用者が挙げたものに無い（どの無効の項目の ID とも合わない）フィルターを、登録順に並べる。</item>
    /// <item>続けて、無効の項目をその順に並べる。登録されたフィルターと ID が合う項目は、同じ位置でそのフィルターに置き換え、
    ///   合わない項目（まだ作っていないフィルター）は、無効の項目のまま残す。</item>
    /// </list>
    /// </summary>
    /// <param name="placeholderIds">XAML に書いた無効の項目の ID（メニューの順）</param>
    /// <param name="filters">登録されたフィルター（登録順）</param>
    public static IReadOnlyList<FilterMenuEntry> Arrange(IReadOnlyList<string> placeholderIds, IReadOnlyList<IImageFilter> filters)
    {
        ArgumentNullException.ThrowIfNull(placeholderIds);
        ArgumentNullException.ThrowIfNull(filters);

        var placeholders = placeholderIds.ToHashSet(StringComparer.Ordinal);
        var registered = filters.ToDictionary(f => f.Id, StringComparer.Ordinal);

        var entries = new List<FilterMenuEntry>();
        entries.AddRange(filters.Where(f => !placeholders.Contains(f.Id)).Select(FilterMenuEntry.ForFilter));
        entries.AddRange(placeholderIds.Select(id => registered.TryGetValue(id, out var filter)
            ? FilterMenuEntry.ForFilter(filter)
            : FilterMenuEntry.ForPlaceholder(id)));
        return entries;
    }
}
