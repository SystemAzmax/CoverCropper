using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WebDeza.Resources;

namespace WebDeza.Tests.Resources;

/// <summary>
/// XAML の画面の文字列（設計書 F-16。実装計画書 21-2・21-3）: リソースの参照・メニューのアクセスキー・XAML に残った日本語
/// </summary>
public partial class XamlStringsTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>webDeza のすべての XAML（リポジトリの WebDeza フォルダからの相対パス。obj・bin は除く）</summary>
    public static TheoryData<string> XamlFiles
    {
        get
        {
            var root = FindRepoFile("WebDeza");
            var data = new TheoryData<string>();
            foreach (var file in AllXamlFiles())
                data.Add(Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'));
            return data;
        }
    }

    public static TheoryData<string> Languages => new() { "ja-JP", "en-US" };

    [GeneratedRegex(@"\{x:Static res:Strings\.(\w+)\}")]
    private static partial Regex StaticReference();

    [GeneratedRegex("[぀-ヿ一-鿿]")]
    private static partial Regex Japanese();

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [Fact]
    public void StaticReferences_ExistInResources()
    {
        // XAML の {x:Static res:Strings.キー} は、キーが無いと起動したときに例外になる
        var keys = typeof(Strings).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var missing = AllXamlFiles().SelectMany(f => StaticReference().Matches(File.ReadAllText(f)).Select(m => $"{Path.GetFileName(f)}: {m.Groups[1].Value}"))
            .Where(r => !keys.Contains(r[(r.IndexOf(": ", StringComparison.Ordinal) + 2)..]));
        Assert.Empty(missing);
    }

    [Theory]
    [MemberData(nameof(XamlFiles))]
    public void Xaml_HasNoJapaneseOutsideComments(string file)
    {
        // 画面の文字はリソースから出す（実装計画書 21-2・21-3）。日本語はコメントにだけ残る
        var text = Comment().Replace(File.ReadAllText(FindRepoFile(["WebDeza", .. file.Split('/')])), "");
        var lines = text.Split('\n').Where(l => Japanese().IsMatch(l)).Select(l => l.Trim());

        Assert.Empty(lines);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void MenuAccessKeys_DoNotOverlapWithinMenu(string cultureName)
    {
        // 実装計画書 21-2: 言語ごとに、メニューバーと、それぞれのメニューの中で、アクセスキーが重ならない
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var menu = LoadMainWindow().Descendants().Single(e => (string?)e.Attribute(Xaml + "Name") == "MainMenu");
        var groups = new[] { menu }.Concat(menu.Descendants(Presentation + "MenuItem").Where(m => m.Elements(Presentation + "MenuItem").Any()));

        Assert.All(groups, group =>
        {
            var headers = group.Elements(Presentation + "MenuItem").Select(i => Header(i, culture)).ToList();
            var keys = headers.Select(AccessKey).Where(k => k is not null).ToList();
            Assert.True(keys.Count == keys.Distinct().Count(), $"{cultureName}: {string.Join(" / ", headers)}");
        });
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void MenuItems_HaveAccessKey_ExceptFilterPlaceholders(string cultureName)
    {
        // フィルターの無効の項目（登録されたフィルターに置き換わる）のほかは、すべてアクセスキーを持つ
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var menu = LoadMainWindow().Descendants().Single(e => (string?)e.Attribute(Xaml + "Name") == "MainMenu");
        var items = menu.Descendants(Presentation + "MenuItem")
            .Where(i => (string?)i.Parent?.Attribute(Xaml + "Name") != "FilterMenu");

        Assert.All(items, i => Assert.NotNull(AccessKey(Header(i, culture))));
    }

    [Theory]
    [InlineData("元に戻す: ぼかし(_U)", 'U')]
    [InlineData("_Undo: Crop", 'U')]
    [InlineData("C_lose All", 'L')]
    [InlineData("a__b(_R)", 'R')]       // 「__」は文字の「_」
    [InlineData("モザイク…", null)]
    public void AccessKey_IsCharAfterSingleUnderscore(string header, char? expected)
        => Assert.Equal(expected, AccessKey(header));

    // ---------------------------------------------------------------- 補助

    /// <summary>メニューの項目の文字。リソースの参照はその言語の値に、元に戻す・やり直しのバインドは、操作の名前が無いときの文字にする</summary>
    private static string Header(XElement item, CultureInfo culture)
    {
        var header = (string?)item.Attribute("Header") ?? "";
        var key = header switch
        {
            "{Binding UndoHeader}" => nameof(Strings.Menu_Edit_Undo),
            "{Binding RedoHeader}" => nameof(Strings.Menu_Edit_Redo),
            _ => StaticReference().Match(header) is { Success: true } m ? m.Groups[1].Value : null,
        };
        return key is null ? header : Strings.ResourceManager.GetString(key, culture) ?? throw new InvalidOperationException(key);
    }

    /// <summary>アクセスキー（「_」の次の文字を大文字にしたもの。「__」は文字の「_」なので飛ばす）。無ければ null</summary>
    private static char? AccessKey(string header)
    {
        for (int i = 0; i < header.Length - 1; i++)
        {
            if (header[i] != '_') continue;
            if (header[i + 1] == '_') { i++; continue; }
            return char.ToUpperInvariant(header[i + 1]);
        }
        return null;
    }

    private static IEnumerable<string> AllXamlFiles()
        => Directory.GetFiles(FindRepoFile("WebDeza"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Order(StringComparer.Ordinal);

    private static XDocument LoadMainWindow() => XDocument.Load(FindRepoFile("WebDeza", "Views", "MainWindow.xaml"));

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
