using System.IO;
using System.Xml.Linq;

namespace WebDeza.Tests.Views;

/// <summary>
/// MainWindow.xaml と App.xaml の決まり（実装計画書 19-1〜19-3）。MainWindow はアプリのリソースが無いと作れないので、XAML を XML として読んで確かめる
/// </summary>
public class MainWindowXamlTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void Toolbar_AutomationNamesAreButtonTextsBeforeIcons()
    {
        // UI テストはボタンを UI Automation の名前で探す（T12 の［元に戻す］など）。アイコンにしても、名前は前の文字のまま
        // 倍率のボタンは、ステータスバーの右へ移した（実装計画書 23-2）
        var names = ToolbarButtons().Select(AutomationName);

        Assert.Equal(new[] { "開く", "保存", "元に戻す", "やり直し" }, names);
    }

    [Fact]
    public void Toolbar_IconButtonsHaveAutomationNameAndToolTip()
    {
        var icons = ToolbarButtons().Where(b => (string?)b.Attribute("Style") == "{StaticResource ToolbarIconButtonStyle}").ToList();

        Assert.Equal(4, icons.Count);
        Assert.All(icons, b =>
        {
            Assert.False(string.IsNullOrEmpty((string?)b.Attribute("AutomationProperties.Name")));
            Assert.False(string.IsNullOrEmpty((string?)b.Attribute("ToolTip")));
        });
    }

    [Fact]
    public void StatusBar_ZoomControlsAreOnTheRight()
    {
        // 実装計画書 23-2（Q24 ①⑨）: 右端に 全体表示・100% ｜ 縮小・スライダー・拡大・入力欄。
        // ボタンの UI Automation の名前とツールチップは、ツールバーにあったときのまま。スライダーと入力欄の名前は「倍率」
        var bar = Load().Descendants(Presentation + "StatusBar").Single();
        var items = bar.Elements(Presentation + "StatusBarItem").ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("Right", (string?)items[0].Attribute("DockPanel.Dock")); // 右を先に置き、残りを文字に使う
        Assert.Equal("StatusText", (string?)items[1].Element(Presentation + "TextBlock")!.Attribute(Xaml + "Name"));
        Assert.Equal("CharacterEllipsis", (string?)items[1].Element(Presentation + "TextBlock")!.Attribute("TextTrimming"));

        var zoom = ByName(bar, "ZoomArea").Elements().ToList();
        Assert.Equal(new[] { "Button", "Button", "Border", "Button", "Slider", "Button", "TextBox" }, zoom.Select(e => e.Name.LocalName));
        Assert.Equal(new[] { "全体", "100%", "－", "＋" }, zoom.Where(e => e.Name.LocalName == "Button").Select(AutomationName));
        Assert.Equal(new[] { "{Binding ZoomToFitCommand}", "{Binding ZoomToActualSizeCommand}", "{Binding ZoomOutCommand}", "{Binding ZoomInCommand}" },
            zoom.Where(e => e.Name.LocalName == "Button").Select(e => (string?)e.Attribute("Command")));
        Assert.Equal(new[] { "全体表示 (Ctrl+0)", "100% (Ctrl+1)", "表示縮小 (Ctrl+-)", "表示拡大 (Ctrl++)" },
            zoom.Where(e => e.Name.LocalName == "Button").Select(e => Ja(e, "ToolTip")));

        var slider = zoom[4];
        Assert.Equal("ZoomSlider", (string?)slider.Attribute(Xaml + "Name"));
        Assert.Equal("{Binding ZoomSliderPosition, Mode=TwoWay}", (string?)slider.Attribute("Value"));
        Assert.Equal("{Binding ZoomSliderTicks}", (string?)slider.Attribute("Ticks"));
        Assert.Equal("{Binding IsZoomEnabled}", (string?)slider.Attribute("IsEnabled"));
        Assert.Equal("倍率", Ja(slider, "AutomationProperties.Name"));

        var input = zoom[6];
        Assert.Equal("ZoomInput", (string?)input.Attribute(Xaml + "Name"));
        Assert.Equal("{Binding ZoomText}", (string?)input.Attribute("Text"));
        Assert.Equal("{Binding IsZoomEnabled}", (string?)input.Attribute("IsEnabled"));
        Assert.Equal("OnNumberInputKeyDown", (string?)input.Attribute("KeyDown")); // Enter で当てはめ、Esc で戻す
        Assert.Equal("倍率", Ja(input, "AutomationProperties.Name"));
    }

    [Fact]
    public void StatusBar_ZoomButtonsAndSliderDoNotTakeFocus()
    {
        // 設計書 4.1・Q24 ⑧: ボタンとスライダーはフォーカスを取らない（キー操作をキャンバスに残す）。入力欄は取る
        var app = XDocument.Load(FindRepoFile("WebDeza", "App.xaml"));

        Assert.Equal("{StaticResource SubtleButtonStyle}", (string?)Style(app, "StatusBarButtonStyle").Attribute("BasedOn"));
        Assert.Equal("False", Setter(app, "SubtleButtonStyle", "Focusable"));
        Assert.Equal("{StaticResource StatusBarButtonStyle}", (string?)Style(app, "StatusBarIconButtonStyle").Attribute("BasedOn"));
        Assert.Equal("False", Setter(app, "ZoomSliderStyle", "Focusable"));
        Assert.Equal("True", Setter(app, "ZoomSliderStyle", "IsMoveToPointEnabled"));
        Assert.Equal(("0", "1"), (Setter(app, "ZoomSliderStyle", "Minimum"), Setter(app, "ZoomSliderStyle", "Maximum")));
        Assert.DoesNotContain(Style(app, "ZoomInputStyle").Elements(Presentation + "Setter"), e => (string?)e.Attribute("Property") == "Focusable");
    }

    [Fact]
    public void ViewMenu_ZoomLevelFocusesZoomInput()
    {
        // 実装計画書 23-2（Q24 ⑤）: ［表示サイズ…］は将来の項目でなくなり、倍率の入力欄にフォーカスを移す
        var view = ByName(Load(), "MainMenu").Elements(Presentation + "MenuItem").Single(m => Ja(m, "Header") == "表示(_V)");
        var item = view.Elements(Presentation + "MenuItem").Single(m => Ja(m, "Header") == "表示サイズ(_S)…");

        Assert.Equal("{Binding ShowZoomInputCommand}", (string?)item.Attribute("Command"));
        Assert.Null(item.Attribute("IsEnabled"));
    }

    [Fact]
    public void EditPanel_SectionsAreCardsWithIcons()
    {
        // 実装計画書 19-2: セクションはカード（PanelSectionStyle）で、見出しのアイコンは Tag。名前（x:Name）は UI テストが使うので変えない
        var sections = Load().Descendants(Presentation + "Expander").ToList();

        Assert.Equal(new[] { "SelectionSection", "FilterSection" }, sections.Select(e => (string?)e.Attribute(Xaml + "Name")));
        Assert.Equal(new[] { "選択範囲", "フィルター" }, sections.Select(e => Ja(e, "Header")));
        Assert.All(sections, e =>
        {
            Assert.Equal("{StaticResource PanelSectionStyle}", (string?)e.Attribute("Style"));
            Assert.False(string.IsNullOrEmpty((string?)e.Attribute("Tag")));
        });
    }

    [Fact]
    public void EditPanel_PrimaryActionsAreAccentButtons()
    {
        // セクションの主な操作（［切り抜き］［適用］）だけをアクセントの色にする
        var primary = Load().Descendants(Presentation + "Button")
            .Where(b => (string?)b.Attribute("Style") == "{StaticResource PanelPrimaryButtonStyle}")
            .Select(b => (string?)b.Attribute(Xaml + "Name"));

        Assert.Equal(new[] { "CropButton", "FilterApplyButton" }, primary);
    }

    [Fact]
    public void EmptyState_HasIconTextAndOpenButton()
    {
        // 実装計画書 19-3: 画像が無いときの案内は、点線の枠・アイコン・案内文・［開く］。［開く］は OpenCommand で、名前はツールバーと同じ「開く」
        var empty = ByName(Load(), "EmptyState");

        Assert.Single(empty.Descendants(Presentation + "Rectangle"), r => (string?)r.Attribute("Style") == "{StaticResource EmptyStateFrameStyle}");
        Assert.Single(empty.Descendants(Presentation + "TextBlock"), t => (string?)t.Attribute("Style") == "{StaticResource EmptyStateIconStyle}"
            && !string.IsNullOrEmpty((string?)t.Attribute("Text")));
        Assert.Equal("{x:Static root:Messages.Placeholder}", (string?)ByName(empty, "PlaceholderText").Attribute("Text"));

        var open = ByName(empty, "EmptyStateOpenButton");
        Assert.Equal("{Binding OpenCommand}", (string?)open.Attribute("Command"));
        Assert.Equal("開く", Ja(open, "AutomationProperties.Name"));
        Assert.Equal("{StaticResource EmptyStateButtonStyle}", (string?)open.Attribute("Style"));
    }

    [Fact]
    public void EmptyState_FrameSharesCornerWithDropHighlightButNotItsColor()
    {
        // 角の丸みは D&D 中のハイライトとそろえる。色はハイライトの青にしない（UI テストの T03 は、D&D していないときに青の画素が無いことを確かめる）
        var app = XDocument.Load(FindRepoFile("WebDeza", "App.xaml"));

        Assert.Equal("{StaticResource DropAreaCornerRadius}", Setter(app, "DropHighlightStyle", "CornerRadius"));
        Assert.Equal("{StaticResource DropAreaRadius}", Setter(app, "EmptyStateFrameStyle", "RadiusX"));
        Assert.Equal("{StaticResource DropAreaRadius}", Setter(app, "EmptyStateFrameStyle", "RadiusY"));
        Assert.Equal(ResourceValue(app, "DropAreaCornerRadius"), ResourceValue(app, "DropAreaRadius"));
        Assert.NotEqual(Setter(app, "DropHighlightStyle", "BorderBrush"), Setter(app, "EmptyStateFrameStyle", "Stroke"));
        Assert.Equal("False", Setter(app, "EmptyStateButtonStyle", "Focusable"));
    }

    [Fact]
    public void HelpMenu_IsLastAndListsAppInfoInKitOrder()
    {
        // 実装計画書 20-1〜20-3（Q19）: メニューバーの最後に［ヘルプ］。StoreReleaseKit の「アプリの情報」の順に並べる
        var menu = ByName(Load(), "MainMenu");
        var help = menu.Elements(Presentation + "MenuItem").Last();

        Assert.Equal("HelpMenu", (string?)help.Attribute(Xaml + "Name"));
        Assert.Equal("ヘルプ(_H)", Ja(help, "Header"));
        var items = help.Elements(Presentation + "MenuItem").ToList();
        Assert.Equal(new[] { "このアプリについて(_A)", "ライセンス情報(_L)", "使い方(_U)" }, items.Select(i => Ja(i, "Header")));
        Assert.Equal("{Binding ShowAboutCommand}", (string?)items[0].Attribute("Command"));
        Assert.Equal("{Binding OpenThirdPartyNoticesCommand}", (string?)items[1].Attribute("Command"));
        Assert.Equal("{Binding OpenUserGuideCommand}", (string?)items[2].Attribute("Command"));
    }

    [Fact]
    public void ViewMenu_EndsWithLanguageMenu()
    {
        // 実装計画書 21-1（設計書 F-16）: ［表示］の最後に［言語 (Language)］。中は［日本語］［English］で、選んである言語にチェック。
        // 25-1 から、区切りと［言語 (Language)］の間に［テーマ］が入る
        var root = Load().Root!;
        Assert.Equal("clr-namespace:WebDeza.Resources", (string?)root.Attribute(XNamespace.Xmlns + "res"));
        var view = ByName(root, "MainMenu").Elements(Presentation + "MenuItem").Single(m => Ja(m, "Header") == "表示(_V)");
        var children = view.Elements().ToList();

        Assert.Equal(Presentation + "Separator", children[^3].Name);
        Assert.Equal("ThemeMenu", (string?)children[^2].Attribute(Xaml + "Name"));
        var language = children[^1];
        Assert.Equal("LanguageMenu", (string?)language.Attribute(Xaml + "Name"));
        Assert.Equal("{x:Static res:Strings.Menu_View_Language}", (string?)language.Attribute("Header"));

        var items = language.Elements(Presentation + "MenuItem").ToList();
        Assert.Equal(new[] { "{x:Static res:Strings.Menu_View_Language_Japanese}", "{x:Static res:Strings.Menu_View_Language_English}" },
            items.Select(i => (string?)i.Attribute("Header")));
        Assert.Equal(new[] { "ja", "en" }, items.Select(i => (string?)i.Attribute("CommandParameter")));
        Assert.All(items, i => Assert.Equal("{Binding SelectLanguageCommand}", (string?)i.Attribute("Command")));
        Assert.Equal(new[] { "{Binding IsJapaneseSelected, Mode=OneWay}", "{Binding IsEnglishSelected, Mode=OneWay}" },
            items.Select(i => (string?)i.Attribute("IsChecked")));
        // Fluent テーマは IsCheckable の項目にだけチェックを出す（付けないと、チェックが見えない）
        Assert.All(items, i => Assert.Equal("True", (string?)i.Attribute("IsCheckable")));
    }

    [Fact]
    public void ViewMenu_HasThemeMenuBeforeLanguage()
    {
        // 実装計画書 25-1（設計書 4.3・F-12・V59。Q26 ③）: ［表示］の区切りの後、［言語 (Language)］の前に［テーマ(_T)］。
        // 中は［ダーク(_D)］［ライト(_L)］［Windows の設定に合わせる(_W)］で、選んであるテーマにチェック
        var view = ByName(Load(), "MainMenu").Elements(Presentation + "MenuItem").Single(m => Ja(m, "Header") == "表示(_V)");
        var children = view.Elements().ToList();
        var theme = children.Single(e => (string?)e.Attribute(Xaml + "Name") == "ThemeMenu");
        int index = children.IndexOf(theme);

        Assert.Equal(Presentation + "Separator", children[index - 1].Name);
        Assert.Equal("LanguageMenu", (string?)children[index + 1].Attribute(Xaml + "Name"));
        Assert.Equal("テーマ(_T)", Ja(theme, "Header"));

        var items = theme.Elements(Presentation + "MenuItem").ToList();
        Assert.Equal(new[] { "ダーク(_D)", "ライト(_L)", "Windows の設定に合わせる(_W)" }, items.Select(i => Ja(i, "Header")));
        Assert.Equal(new[] { "dark", "light", "system" }, items.Select(i => (string?)i.Attribute("CommandParameter")));
        Assert.All(items, i => Assert.Equal("{Binding SelectThemeCommand}", (string?)i.Attribute("Command")));
        Assert.Equal(new[] { "{Binding IsDarkThemeSelected, Mode=OneWay}", "{Binding IsLightThemeSelected, Mode=OneWay}",
            "{Binding IsSystemThemeSelected, Mode=OneWay}" }, items.Select(i => (string?)i.Attribute("IsChecked")));
        Assert.All(items, i => Assert.Equal("True", (string?)i.Attribute("IsCheckable")));
    }

    [Fact]
    public void App_ThemeModeInXamlIsDefaultDark()
    {
        // 実装計画書 25-1: App.xaml には既定のダークを書き（Fluent の辞書をウィンドウより前に読み込むため）、
        // 起動したときに設定のテーマへコードで切り替える。Windows の設定に合わせる（System）を既定にしない（Q26 ②）
        var app = XDocument.Load(FindRepoFile("WebDeza", "App.xaml"));

        Assert.Equal("Dark", (string?)app.Root!.Attribute("ThemeMode"));
    }

    [Fact]
    public void FileMenu_HasSettingsMenuBeforeExit()
    {
        // 実装計画書 22-1・22-5（設計書 4.3・F-17。Q23 ①）: ［ファイル］の［終了］の前に、区切りと［設定］。
        // 中は［既定値に戻す…］［書き出し…］［読み込み…］
        var file = ByName(Load(), "MainMenu").Elements(Presentation + "MenuItem").First();
        Assert.Equal("ファイル(_F)", Ja(file, "Header"));
        var children = file.Elements().ToList();

        Assert.Equal("終了(_X)", Ja(children[^1], "Header"));
        Assert.Equal(Presentation + "Separator", children[^2].Name);
        var settings = children[^3];
        Assert.Equal("SettingsMenu", (string?)settings.Attribute(Xaml + "Name"));
        Assert.Equal("設定(_G)", Ja(settings, "Header"));
        Assert.Equal(Presentation + "Separator", children[^4].Name);
        Assert.Equal("すべて保存(_A)…", Ja(children[^5], "Header"));

        var items = settings.Elements(Presentation + "MenuItem").ToList();
        Assert.Equal(new[] { "既定値に戻す(_R)…", "書き出し(_E)…", "読み込み(_I)…" }, items.Select(i => Ja(i, "Header")));
        Assert.Equal(new[] { "{Binding ResetSettingsCommand}", "{Binding ExportSettingsCommand}", "{Binding ImportSettingsCommand}" },
            items.Select(i => (string?)i.Attribute("Command")));
    }

    [Fact]
    public void AppIcon_IsUsedByExeAndMainWindow()
    {
        // アイコンは tools/IconGenerator の --app webdeza で作る。exe（ApplicationIcon）とメインウィンドウ（Icon）の両方につなぐ
        Assert.True(File.Exists(FindRepoFile("WebDeza", "Assets", "AppIcon.ico")));
        Assert.Equal("/Assets/AppIcon.ico", (string?)Load().Root!.Attribute("Icon"));

        var csproj = XDocument.Load(FindRepoFile("WebDeza", "WebDeza.csproj"));
        Assert.Equal(@"Assets\AppIcon.ico", (string?)csproj.Descendants("ApplicationIcon").Single());
        Assert.Single(csproj.Descendants("Resource"), e => (string?)e.Attribute("Include") == @"Assets\AppIcon.ico");
    }

    private static XElement ByName(XContainer root, string name) =>
        root.Descendants().Single(e => (string?)e.Attribute(Xaml + "Name") == name);

    private static XElement Style(XDocument app, string styleKey) =>
        app.Descendants(Presentation + "Style").Single(e => (string?)e.Attribute(Xaml + "Key") == styleKey);

    private static string? Setter(XDocument app, string styleKey, string property) =>
        (string?)Style(app, styleKey)
            .Elements(Presentation + "Setter").Single(e => (string?)e.Attribute("Property") == property).Attribute("Value");

    private static string ResourceValue(XDocument app, string key) =>
        app.Descendants().Single(e => (string?)e.Attribute(Xaml + "Key") == key).Value.Trim();

    private static string? AutomationName(XElement button) =>
        Ja(button, "AutomationProperties.Name") ?? Ja(button, "Content");

    /// <summary>
    /// 属性の値。リソースの参照（{x:Static res:Strings.キー}）は、日本語のリソースの値にする（実装計画書 21-2。
    /// 画面の文字列をリソースに移しても、UI テストが探す日本語の名前が変わっていないことを確かめるため）
    /// </summary>
    internal static string? Ja(XElement element, string attribute)
    {
        var value = (string?)element.Attribute(attribute);
        const string prefix = "{x:Static res:Strings.";
        if (value is null || !value.StartsWith(prefix, StringComparison.Ordinal)) return value;
        var key = value[prefix.Length..^1];
        return WebDeza.Resources.Strings.ResourceManager.GetString(key, System.Globalization.CultureInfo.GetCultureInfo("ja-JP"))
            ?? throw new InvalidOperationException($"リソースに {key} がありません");
    }

    private static XDocument Load() => XDocument.Load(FindRepoFile("WebDeza", "Views", "MainWindow.xaml"));

    private static List<XElement> ToolbarButtons()
    {
        var toolbar = Load().Descendants(Presentation + "StackPanel")
            .Single(e => (string?)e.Attribute(Xaml + "Name") == "ToolbarArea");
        return toolbar.Elements(Presentation + "Button").ToList();
    }

    /// <summary>テストの出力フォルダから上へたどって、リポジトリのファイル（WebDeza/Views/MainWindow.xaml など）を探す</summary>
    internal static string FindRepoFile(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CoverCropper.slnx")))
                return Path.Combine([dir.FullName, .. parts]);
        }
        throw new InvalidOperationException("リポジトリのフォルダ（CoverCropper.slnx）が見つからない");
    }
}
