using System.Text.Json;
using System.Text.Json.Nodes;
using WebDeza.UiTests.Infrastructure;

namespace WebDeza.UiTests.Scenarios;

/// <summary>
/// T26 テーマ（設計書 6.4・6.5・F-12。実装計画書 25-3）。起動するとダーク・メニューでライトにするとその場で明るくなり、
/// 次の起動でもライト・設定に値が無いとダーク、のうち自動で判定できるもの。明暗は、メインウィンドウの上の帯
/// （タイトルバー・メニュー・ツールバー）の明るさで見分ける。画面の文字は日本語だけで確かめる
/// </summary>
[Collection(UiCollection.Name)]
public sealed class T26ThemeTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>これより暗ければダーク（Fluent テーマのダークの背景は 32 前後、ライトは 240 前後）</summary>
    private const double DarkBelow = 100;

    /// <summary>これより明るければライト</summary>
    private const double LightAbove = 170;

    [UiFact]
    [Trait("No", "T26")]
    public void T26_DefaultDark_SwitchToLight_StaysLightAfterRestart()
    {
        var app = LaunchWebDeza();
        Thread.Sleep(800);
        double first = app.ChromeBrightness();
        var checks = ThemeChecks(app);
        Check.That("T26 起動する（設定のテーマはダーク） → 画面が暗く、［表示］→［テーマ］の［ダーク］にチェック",
            first < DarkBelow && checks == "ダーク(D)", $"明るさ {first:F0} ／ チェック {checks}");

        app.Driver.Menu("表示", "テーマ", "ライト");
        bool light = Waits.Until(() => app.ChromeBrightness() > LightAbove, TimeSpan.FromSeconds(5));
        double switched = app.ChromeBrightness();
        checks = ThemeChecks(app);
        string? saved = SavedTheme();
        Check.That("T26 ［表示］→［テーマ］→［ライト］ → その場で明るくなり、［ライト］にチェック。設定に light を保存する",
            light && checks == "ライト(L)" && saved == "light", $"明るさ {first:F0} → {switched:F0} ／ チェック {checks} ／ 設定 {saved}");

        app.Driver.Menu("ファイル", "終了");
        bool exited = app.Driver.WaitForExit(TimeSpan.FromSeconds(10));
        var restarted = LaunchAnotherWebDeza();
        Thread.Sleep(800);
        double again = restarted.ChromeBrightness();
        checks = ThemeChecks(restarted);
        Check.That("T26 終了して起動し直す → ライトで開き、［ライト］にチェック",
            exited && again > LightAbove && checks == "ライト(L)", $"終了 {exited} ／ 明るさ {again:F0} ／ チェック {checks}");

        restarted.Driver.Menu("表示", "テーマ", "ダーク");
        bool dark = Waits.Until(() => restarted.ChromeBrightness() < DarkBelow, TimeSpan.FromSeconds(5));
        Check.That("T26 ［表示］→［テーマ］→［ダーク］ → その場で暗くなり、設定に dark を保存する",
            dark && SavedTheme() == "dark", $"明るさ {restarted.ChromeBrightness():F0} ／ 設定 {SavedTheme()}");
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T26")]
    public void T26_NoThemeSetting_StartsDark()
    {
        // 設定にテーマが無い（今までの設定ファイル）・知らない値 → ダーク（実装計画書 Q26 ②）
        foreach (var value in new[] { null, "blue" })
        {
            WebDezaSettings.Reset();
            var o = JsonNode.Parse(File.ReadAllText(WebDezaSettings.FilePath))!.AsObject();
            if (value is null) o.Remove("Theme");
            else o["Theme"] = value;
            File.WriteAllText(WebDezaSettings.FilePath, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            var app = LaunchAnotherWebDeza();
            Thread.Sleep(800);
            double brightness = app.ChromeBrightness();
            string checks = ThemeChecks(app);
            Check.That($"T26 設定のテーマが {value ?? "無い"} で起動する → ダークで、［ダーク］にチェック",
                brightness < DarkBelow && checks == "ダーク(D)", $"明るさ {brightness:F0} ／ チェック {checks}");
            app.Driver.Menu("ファイル", "終了");
            app.Driver.WaitForExit(TimeSpan.FromSeconds(10));
        }
        Check.AssertAll();
    }

    /// <summary>［表示］→［テーマ］で、チェックの付いた項目の名前（複数なら「 / 」でつなぐ。無ければ空）</summary>
    private static string ThemeChecks(WebDezaApp app) =>
        string.Join(" / ", app.Driver.MenuChecks("表示", "テーマ").Where(i => i.Checked).Select(i => i.Name));

    /// <summary>設定ファイルのテーマ（無ければ null）</summary>
    private static string? SavedTheme() =>
        (string?)JsonNode.Parse(File.ReadAllText(WebDezaSettings.FilePath))?["Theme"];
}
