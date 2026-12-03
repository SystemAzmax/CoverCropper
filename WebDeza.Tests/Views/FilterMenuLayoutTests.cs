using WebDeza.Imaging.Filters;
using WebDeza.Views;

namespace WebDeza.Tests.Views;

/// <summary>メニュー［フィルター］の並べ方（設計書 F-06・4.3、V47）</summary>
public class FilterMenuLayoutTests
{
    private static string Describe(FilterMenuEntry entry)
        => entry.Filter is { } filter ? filter.Id : "(" + entry.PlaceholderId + ")";

    [Fact]
    public void Arrange_PutsOtherFiltersFirst_AndReplacesPlaceholdersInPlace()
    {
        // V47: 無効の項目の並び（mosaic・invert・まだ無いもの）と、登録されたフィルター（blur・basic・mosaic・invert）
        string[] placeholders = { "sepia", "invert", "emboss", "mosaic", "edges" };
        IImageFilter[] filters = { new BlurFilter(), new FakeFilter("basic"), new MosaicFilter(), new FakeFilter("invert") };

        var entries = FilterMenuLayout.Arrange(placeholders, filters);

        // blur・basic が先頭に登録順で並ぶ。mosaic・invert は無効の項目と同じ位置で置き換わる。まだ無いものは、無効のまま同じ位置に残る
        Assert.Equal(new[] { "blur", "basic", "(sepia)", "invert", "(emboss)", "mosaic", "(edges)" }, entries.Select(Describe));
        Assert.Same(filters[2], entries[5].Filter);
        Assert.Same(filters[3], entries[3].Filter);
    }

    [Fact]
    public void Arrange_KeepsRegistrationOrderOfOtherFilters()
    {
        // 利用者が挙げたものに無いフィルター（テスト用のものなど）は、何番目に登録しても先頭に登録順で並ぶ
        IImageFilter[] filters = { new FakeFilter("z"), new MosaicFilter(), new FakeFilter("a") };

        var entries = FilterMenuLayout.Arrange(new[] { "mosaic", "edges" }, filters);

        Assert.Equal(new[] { "z", "a", "mosaic", "(edges)" }, entries.Select(Describe));
    }

    [Fact]
    public void Arrange_NoFilters_KeepsAllPlaceholders()
    {
        var entries = FilterMenuLayout.Arrange(new[] { "mosaic", "invert" }, Array.Empty<IImageFilter>());

        Assert.Equal(new[] { "(mosaic)", "(invert)" }, entries.Select(Describe));
        Assert.All(entries, e => Assert.Null(e.Filter));
    }

    [Fact]
    public void Arrange_NoPlaceholders_ListsFiltersInRegistrationOrder()
    {
        IImageFilter[] filters = { new BlurFilter(), new MosaicFilter() };

        var entries = FilterMenuLayout.Arrange(Array.Empty<string>(), filters);

        Assert.Equal(new[] { "blur", "mosaic" }, entries.Select(Describe));
        Assert.All(entries, e => Assert.Null(e.PlaceholderId));
    }
}
