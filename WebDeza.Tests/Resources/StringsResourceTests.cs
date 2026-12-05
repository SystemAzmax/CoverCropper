using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WebDeza.Resources;

namespace WebDeza.Tests.Resources;

/// <summary>
/// 画面の文字列のリソース（WebDeza/Resources/Strings.resx が英語、Strings.ja.resx が日本語。設計書 F-16。実装計画書 21-1）。
/// 文字列を移していく 21-2 以降も、ここで英語と日本語の抜けを見つける
/// </summary>
public partial class StringsResourceTests
{
    private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja-JP");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void EnglishAndJapanese_HaveSameKeys()
    {
        var english = LoadResx("Strings.resx");
        var japanese = LoadResx("Strings.ja.resx");

        Assert.Empty(english.Keys.Except(japanese.Keys));       // 英語にだけあるキー（日本語の抜け）
        Assert.Empty(japanese.Keys.Except(english.Keys));       // 日本語にだけあるキー（英語の抜け）
    }

    [Fact]
    public void EnglishAndJapanese_HaveSamePlaceholders()
    {
        // {0}・{1:N0} などの番号がそろっていないと、string.Format で値が抜けるか例外になる
        var english = LoadResx("Strings.resx");
        var japanese = LoadResx("Strings.ja.resx");

        Assert.All(english.Keys.Intersect(japanese.Keys), key =>
            Assert.True(Placeholders(english[key]).SetEquals(Placeholders(japanese[key])),
                $"{key}: 英語 {string.Join(",", Placeholders(english[key]))} / 日本語 {string.Join(",", Placeholders(japanese[key]))}"));
    }

    [Fact]
    public void Values_AreNotBlank()
    {
        Assert.All(LoadResx("Strings.resx").Concat(LoadResx("Strings.ja.resx")), pair =>
            Assert.False(string.IsNullOrWhiteSpace(pair.Value), pair.Key));
    }

    [Fact]
    public void ResourceManager_ReturnsValueOfEachLanguage()
    {
        // ビルドした webDeza.dll（英語）と ja\webDeza.resources.dll（日本語）から、resx の値がそのまま出る
        var english = LoadResx("Strings.resx");
        var japanese = LoadResx("Strings.ja.resx");

        Assert.All(english, pair => Assert.Equal(pair.Value, Strings.ResourceManager.GetString(pair.Key, English)));
        Assert.All(japanese, pair => Assert.Equal(pair.Value, Strings.ResourceManager.GetString(pair.Key, Japanese)));
    }

    [Fact]
    public void M32_HasJapaneseAndEnglishLines_CurrentLanguageFirst()
    {
        // Q21 ②: 切り替えた先の言語によらず読めるように 2 行。今の画面の言語を先にする
        var english = Strings.ResourceManager.GetString(nameof(Strings.M32_LanguageChanged), English)!.Split('\n');
        var japanese = Strings.ResourceManager.GetString(nameof(Strings.M32_LanguageChanged), Japanese)!.Split('\n');

        Assert.Equal(2, english.Length);
        Assert.Equal(new[] { english[1], english[0] }, japanese);
        Assert.Matches(@"^[\x20-\x7E]+$", english[0]);
        Assert.Equal("次の起動から表示の言語が切り替わります。", japanese[0]);
    }

    [Fact]
    public void LanguageNames_AreWrittenInTheirOwnLanguage()
    {
        // Q21 ①: ［日本語］［English］は、どの言語の画面でも同じ。［言語 (Language)］は日本語の画面で英語を添える
        foreach (var culture in new[] { English, Japanese })
        {
            Assert.Equal("日本語(_J)", Strings.ResourceManager.GetString(nameof(Strings.Menu_View_Language_Japanese), culture));
            Assert.Equal("_English", Strings.ResourceManager.GetString(nameof(Strings.Menu_View_Language_English), culture));
        }
        Assert.Equal("_Language", Strings.ResourceManager.GetString(nameof(Strings.Menu_View_Language), English));
        Assert.Equal("言語 (Language)(_L)", Strings.ResourceManager.GetString(nameof(Strings.Menu_View_Language), Japanese));
    }

    [Fact]
    public void ThemeNames_EnglishAndJapanese()
    {
        // 実装計画書 25-1（V59）: ［テーマ］と、その中の 3 つ
        Assert.Equal(new[] { "_Theme", "_Dark", "_Light", "Use _Windows Setting" }, ThemeStrings(English));
        Assert.Equal(new[] { "テーマ(_T)", "ダーク(_D)", "ライト(_L)", "Windows の設定に合わせる(_W)" }, ThemeStrings(Japanese));

        static string?[] ThemeStrings(CultureInfo culture) =>
            new[] { nameof(Strings.Menu_View_Theme), nameof(Strings.Menu_View_Theme_Dark), nameof(Strings.Menu_View_Theme_Light),
                nameof(Strings.Menu_View_Theme_System) }
            .Select(key => Strings.ResourceManager.GetString(key, culture)).ToArray();
    }

    [Fact]
    public void Strings_FollowsUiCulture_JapaneseInTests()
    {
        // テストは日本語に固定している（TestCulture）。ここが英語になると、日本語で判定するテストが通らない
        Assert.Equal("言語 (Language)(_L)", Strings.Menu_View_Language);
        Assert.Equal(Strings.M32_LanguageChanged, Messages.M32_LanguageChanged);
    }

    // ---------------------------------------------------------------- 補助

    [GeneratedRegex(@"\{(\d+)(?:[,:][^}]*)?\}")]
    private static partial Regex PlaceholderPattern();

    private static HashSet<int> Placeholders(string text)
        => PlaceholderPattern().Matches(text).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToHashSet();

    /// <summary>resx を XML として読み、キー → 値（XML の改行は \n）</summary>
    private static Dictionary<string, string> LoadResx(string fileName)
        => XDocument.Load(FindRepoFile("WebDeza", "Resources", fileName)).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!, StringComparer.Ordinal);

    /// <summary>テストの出力フォルダから上へたどって、リポジトリのファイルを探す</summary>
    private static string FindRepoFile(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CoverCropper.slnx")))
                return Path.Combine([dir.FullName, .. parts]);
        }
        throw new InvalidOperationException("リポジトリのフォルダ（CoverCropper.slnx）が見つからない");
    }
}
