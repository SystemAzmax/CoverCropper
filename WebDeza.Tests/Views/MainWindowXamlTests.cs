using System.IO;
using System.Xml.Linq;

namespace WebDeza.Tests.Views;

/// <summary>
/// MainWindow.xaml の決まり（実装計画書 19-1・19-2）。MainWindow はアプリのリソースが無いと作れないので、XAML を XML として読んで確かめる
/// </summary>
public class MainWindowXamlTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void Toolbar_AutomationNamesAreButtonTextsBeforeIcons()
    {
        // UI テストはボタンを UI Automation の名前で探す（T12 の［元に戻す］など）。アイコンにしても、名前は前の文字のまま
        var names = ToolbarButtons().Select(AutomationName);

        Assert.Equal(new[] { "開く", "保存", "元に戻す", "やり直し", "全体", "100%", "－", "＋" }, names);
    }

    [Fact]
    public void Toolbar_IconButtonsHaveAutomationNameAndToolTip()
    {
        var icons = ToolbarButtons().Where(b => (string?)b.Attribute("Style") == "{StaticResource ToolbarIconButtonStyle}").ToList();

        Assert.Equal(7, icons.Count);
        Assert.All(icons, b =>
        {
            Assert.False(string.IsNullOrEmpty((string?)b.Attribute("AutomationProperties.Name")));
            Assert.False(string.IsNullOrEmpty((string?)b.Attribute("ToolTip")));
        });
    }

    [Fact]
    public void EditPanel_SectionsAreCardsWithIcons()
    {
        // 実装計画書 19-2: セクションはカード（PanelSectionStyle）で、見出しのアイコンは Tag。名前（x:Name）は UI テストが使うので変えない
        var sections = Load().Descendants(Presentation + "Expander").ToList();

        Assert.Equal(new[] { "SelectionSection", "FilterSection" }, sections.Select(e => (string?)e.Attribute(Xaml + "Name")));
        Assert.Equal(new[] { "選択範囲", "フィルター" }, sections.Select(e => (string?)e.Attribute("Header")));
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

    private static string? AutomationName(XElement button) =>
        (string?)button.Attribute("AutomationProperties.Name") ?? (string?)button.Attribute("Content");

    private static XDocument Load() => XDocument.Load(FindMainWindowXaml());

    private static List<XElement> ToolbarButtons()
    {
        var toolbar = Load().Descendants(Presentation + "StackPanel")
            .Single(e => (string?)e.Attribute(Xaml + "Name") == "ToolbarArea");
        return toolbar.Elements(Presentation + "Button").ToList();
    }

    /// <summary>テストの出力フォルダから上へたどって、リポジトリの WebDeza/Views/MainWindow.xaml を探す</summary>
    private static string FindMainWindowXaml()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CoverCropper.slnx")))
                return Path.Combine(dir.FullName, "WebDeza", "Views", "MainWindow.xaml");
        }
        throw new InvalidOperationException("リポジトリのフォルダ（CoverCropper.slnx）が見つからない");
    }
}
