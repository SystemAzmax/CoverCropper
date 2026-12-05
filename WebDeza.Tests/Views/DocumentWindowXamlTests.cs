using System.Globalization;
using System.Xml.Linq;
using WebDeza.Views.Canvas;
using WebDeza.Views.Workspace;

namespace WebDeza.Tests.Views;

/// <summary>
/// 子ウィンドウの角丸と影（実装計画書 24-1・Q25。設計書 V58）。DocumentWindow はアプリのリソースが無いと作れないので、
/// App.xaml と DocumentWindow.xaml を XML として読んで確かめる
/// </summary>
public class DocumentWindowXamlTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void Frame_CornersAreRounded8()
    {
        // Q25 ①: 角の丸みは 8 DIP（Windows 11 のウィンドウ・編集パネルのカードと同じ）
        var app = LoadApp();

        Assert.Equal("8", ResourceValue(app, "DocumentWindowCornerRadius"));
        Assert.Equal("{StaticResource DocumentWindowCornerRadius}", Setter(app, "DocumentWindowFrameStyle", "CornerRadius"));
    }

    [Fact]
    public void Shadow_ActiveIsDarkerAndLargerThanInactive()
    {
        // Q25 ②: 黒で、明暗によらず同じ（固定の値）。アクティブは下へ 10・ぼかし 28・0.55、そうでないものは下へ 4・ぼかし 12・0.35
        var app = LoadApp();
        var inactive = Shadow(app, "DocumentWindowShadowStyle");
        var active = Shadow(app, "DocumentWindowShadowActiveStyle");

        Assert.Equal(("Black", "270", "4", "12", "0.35"), Values(inactive));
        Assert.Equal(("Black", "270", "10", "28", "0.55"), Values(active));
        Assert.True(Number(active, "Opacity") > Number(inactive, "Opacity"));
        Assert.True(Number(active, "BlurRadius") > Number(inactive, "BlurRadius"));
        Assert.Equal("{StaticResource DocumentWindowShadowStyle}", (string?)Style(app, "DocumentWindowShadowActiveStyle").Attribute("BasedOn"));
    }

    [Fact]
    public void ShadowPlate_MatchesFrameAndIgnoresMouse()
    {
        // 影の板は枠と同じ角の丸みと色（丸めた角の縁で、板の色がにじまないように）。マウスは受けない（縁と角のつかむ所の邪魔をしない）
        var app = LoadApp();

        Assert.Equal(Setter(app, "DocumentWindowFrameStyle", "CornerRadius"), Setter(app, "DocumentWindowShadowStyle", "CornerRadius"));
        Assert.Equal(Setter(app, "DocumentWindowFrameStyle", "Background"), Setter(app, "DocumentWindowShadowStyle", "Background"));
        Assert.Equal("False", Setter(app, "DocumentWindowShadowStyle", "IsHitTestVisible"));
    }

    [Fact]
    public void Shadow_IsOnEmptyPlateBehindFrame_NotOnCanvas()
    {
        // Q25 ③: 影は、枠の後ろに置いた中身の無い板に掛ける。枠・タイトルバー・キャンバスには影（Effect）を掛けない
        var window = XDocument.Load(MainWindowXamlTests.FindRepoFile("WebDeza", "Views", "Workspace", "DocumentWindow.xaml"));
        var root = window.Root!.Elements(Presentation + "Grid").Single();
        var children = root.Elements().ToList();

        Assert.Equal(new[] { "Shadow", "Frame", "ResizeGrips" }, children.Select(e => (string?)e.Attribute(Xaml + "Name")));
        Assert.Equal("{StaticResource DocumentWindowShadowStyle}", (string?)children[0].Attribute("Style"));
        Assert.Empty(children[0].Elements());
        Assert.Equal("FrameContent", (string?)children[1].Elements().Single().Attribute(Xaml + "Name"));

        Assert.DoesNotContain(window.Descendants(), e => e.Attribute("Effect") is not null || e.Name.LocalName.EndsWith(".Effect", StringComparison.Ordinal));
        var app = LoadApp();
        foreach (var key in new[] { "DocumentWindowFrameStyle", "DocumentTitleBarStyle", "DocumentTitleBarActiveStyle" })
            Assert.DoesNotContain(Style(app, key).Elements(Presentation + "Setter"), s => (string?)s.Attribute("Property") == "Effect");
    }

    [Theory]
    [InlineData(8, 7)]
    [InlineData(1, 0)]
    [InlineData(0, 0)]
    public void InnerCornerRadius_IsOuterMinusFrameThickness(double outer, double expected)
    {
        // 中身の切り抜きは、枠の線（1 DIP）の内側の丸みに合わせる。最大化（0）では切り抜かない
        Assert.Equal(expected, DocumentWindow.InnerCornerRadius(outer));
    }

    [Fact]
    public void Chrome_DoesNotIncludeShadow()
    {
        // Q25 ⑥: 影は外側に描くだけで、子ウィンドウの大きさ（新しく開いたときの大きさの計算）に入れない
        Assert.Equal(DocumentWindow.FrameThickness * 2 + EditorCanvas.FitMargin * 2, DocumentWindow.Chrome.Width);
        Assert.Equal(DocumentWindow.FrameThickness * 2 + DocumentWindow.TitleBarHeight + EditorCanvas.FitMargin * 2, DocumentWindow.Chrome.Height);
    }

    private static XDocument LoadApp() => XDocument.Load(MainWindowXamlTests.FindRepoFile("WebDeza", "App.xaml"));

    private static XElement Style(XDocument app, string styleKey) =>
        app.Descendants(Presentation + "Style").Single(e => (string?)e.Attribute(Xaml + "Key") == styleKey);

    private static string? Setter(XDocument app, string styleKey, string property) =>
        (string?)Style(app, styleKey)
            .Elements(Presentation + "Setter").Single(e => (string?)e.Attribute("Property") == property).Attribute("Value");

    private static string ResourceValue(XDocument app, string key) =>
        app.Descendants().Single(e => (string?)e.Attribute(Xaml + "Key") == key).Value.Trim();

    private static XElement Shadow(XDocument app, string styleKey) =>
        Style(app, styleKey).Elements(Presentation + "Setter")
            .Single(e => (string?)e.Attribute("Property") == "Effect")
            .Descendants(Presentation + "DropShadowEffect").Single();

    private static (string?, string?, string?, string?, string?) Values(XElement effect) =>
        ((string?)effect.Attribute("Color"), (string?)effect.Attribute("Direction"), (string?)effect.Attribute("ShadowDepth"),
         (string?)effect.Attribute("BlurRadius"), (string?)effect.Attribute("Opacity"));

    private static double Number(XElement effect, string attribute) =>
        double.Parse((string?)effect.Attribute(attribute) ?? "", CultureInfo.InvariantCulture);
}
