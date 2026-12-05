using FlaUI.Core.AutomationElements;
using FlaUI.Core.WindowsAPI;
using WebDeza.UiTests.Infrastructure;

namespace WebDeza.UiTests.Scenarios;

/// <summary>
/// T08 ズーム（設計書 6.4・6.5・F-03。実装計画書 23-3）。ステータスバーの倍率の操作のうち、自動で判定できるもの
/// （入力欄に数値を入れるとその倍率になる・範囲の外は収める・スライダー・ボタン・［表示サイズ…］）。
/// ホイールのズーム・パン・子ウィンドウの大きさの変更と見た目は、人が確かめる（T18 もホイールのズームを使う）。
/// formats\sample.jpg（1200×900）を使う
/// </summary>
[Collection(UiCollection.Name)]
public sealed class T08ZoomTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static string Sample => UiTestEnvironment.Image("formats", "sample.jpg");

    /// <summary>ズームできる範囲の最大（設計書 F-03）</summary>
    private const int MaxPercent = 3200;

    [UiFact]
    [Trait("No", "T08")]
    public void T08_ZoomInput_SetsPercentClampsAndReverts()
    {
        var app = OpenInWebDeza(Sample);
        int fit = app.ZoomPercent();
        var fitCanvas = app.CaptureCanvas();
        var input = app.Input("ZoomInput");
        var slider = Slider(app);
        double fitPosition = Position(slider);
        Check.That("T08 開いた直後 → 入力欄に全体表示の倍率（100% 未満）が出る", fit is > 0 and < 100, $"{fit}%");

        Enter(app, input, "150");
        int typed = app.ZoomPercent();
        var zoomedCanvas = app.CaptureCanvas();
        double canvasDiff = Pixels.ThumbDiff(fitCanvas, zoomedCanvas);
        Check.That("T08 入力欄に「150」を入れて Enter → 150%。スライダーが右へ動き、キャンバスの絵が変わる",
            typed == 150 && Position(slider) > fitPosition && canvasDiff > 5,
            $"{typed}% ／ スライダー {fitPosition:F3} → {Position(slider):F3} ／ 絵の差 {canvasDiff:F1}");

        Enter(app, input, "５０％");
        Check.That("T08 全角の「５０％」 → 50%", app.ZoomPercent() == 50, InputText(input));

        Enter(app, input, "99999");
        Check.That($"T08 範囲の外の「99999」 → 最大の {MaxPercent}% に収まり、スライダーは右端",
            app.ZoomPercent() == MaxPercent && Math.Abs(Position(slider) - 1) < 0.001, $"{InputText(input)} ／ スライダー {Position(slider):F3}");

        int min = Math.Min(fit, 10);
        Enter(app, input, "1");
        Check.That($"T08 範囲の外の「1」 → 最小の {min}%（全体表示の倍率と 10% の小さい方）に収まり、スライダーは左端",
            app.ZoomPercent() == min && Position(slider) < 0.001, $"{InputText(input)} ／ スライダー {Position(slider):F3}");

        Enter(app, input, "abc");
        Check.That("T08 数値でない「abc」 → 入力欄が元の倍率に戻る", app.ZoomPercent() == min, InputText(input));

        AppDriver.SetValue(input, "400");
        input.Focus();
        Thread.Sleep(100);
        app.Driver.Press(VirtualKeyShort.ESCAPE);
        Thread.Sleep(300);
        Check.That("T08 「400」を入れて Esc → 倍率は変わらず、入力欄が元の倍率に戻る", app.ZoomPercent() == min, InputText(input));
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T08")]
    public void T08_StatusBarButtonsSliderAndZoomLevelMenu()
    {
        var app = OpenInWebDeza(Sample);
        int fit = app.ZoomPercent();
        var slider = Slider(app);

        AppDriver.Invoke(Button(app, "100%"));
        bool actual = Waits.Until(() => app.ZoomPercent() == 100, TimeSpan.FromSeconds(3));
        double actualPosition = Position(slider);
        AppDriver.Invoke(Button(app, "＋"));
        bool zoomedIn = Waits.Until(() => app.ZoomPercent() > 100, TimeSpan.FromSeconds(3));
        int afterIn = app.ZoomPercent();
        AppDriver.Invoke(Button(app, "－"));
        AppDriver.Invoke(Button(app, "－"));
        bool zoomedOut = Waits.Until(() => app.ZoomPercent() < 100, TimeSpan.FromSeconds(3));
        int afterOut = app.ZoomPercent();
        AppDriver.Invoke(Button(app, "全体"));
        bool fitAgain = Waits.Until(() => app.ZoomPercent() == fit, TimeSpan.FromSeconds(3));
        Check.That("T08 ステータスバーの［100%］［＋］［－］［－］［全体］ → 入力欄が 100% → 大きく → 100% 未満 → 全体表示の倍率",
            actual && zoomedIn && zoomedOut && fitAgain,
            $"{fit}% → 100% → {afterIn}% → {afterOut}% → {app.ZoomPercent()}%");

        // スライダーの真ん中は、範囲の両端の倍率の相乗平均（目盛りが対数のため）
        int min = Math.Min(fit, 10);
        slider.Patterns.RangeValue.Pattern.SetValue(0.5);
        int expected = (int)Math.Round(Math.Sqrt((double)min * MaxPercent));
        bool middle = Waits.Until(() => Math.Abs(app.ZoomPercent() - expected) <= 1, TimeSpan.FromSeconds(3));
        Check.That($"T08 スライダーを真ん中（0.5）へ → 入力欄が約 {expected}%（対数の目盛り）。100% の位置は真ん中より左",
            middle && actualPosition is > 0 and < 0.5, $"{app.ZoomPercent()}% ／ 100% の位置 {actualPosition:F3}");

        app.Shortcut(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_1);
        bool shortcut = Waits.Until(() => app.ZoomPercent() == 100 && Math.Abs(Position(slider) - actualPosition) < 0.001, TimeSpan.FromSeconds(3));
        Check.That("T08 Ctrl+1 → 入力欄が 100%、スライダーが 100% の位置に戻る", shortcut, $"{app.ZoomPercent()}% ／ {Position(slider):F3}");

        app.Driver.Menu("表示", "表示サイズ");
        Thread.Sleep(400);
        var focused = app.Main.Automation.FocusedElement();
        Check.That("T08 ［表示］→［表示サイズ…］ → 倍率の入力欄にフォーカスが移る", focused?.AutomationId == "ZoomInput", focused?.AutomationId ?? "(無し)");

        Enter(app, app.Input("ZoomInput"), "250");
        Check.That("T08 そのまま「250」を入れて Enter → 250%", app.ZoomPercent() == 250, $"{app.ZoomPercent()}%");

        app.CloseAll();
        bool disabled = Waits.Until(() => !slider.IsEnabled && !app.Input("ZoomInput").IsEnabled && app.ZoomPercent() == -1, TimeSpan.FromSeconds(5));
        Check.That("T08 画像をすべて閉じる → 倍率の入力欄は空で、入力欄とスライダーは無効", disabled,
            $"入力欄「{InputText(app.Input("ZoomInput"))}」 有効 {app.Input("ZoomInput").IsEnabled} ／ スライダー 有効 {slider.IsEnabled}");
        Check.AssertAll();
    }

    private static AutomationElement Slider(WebDezaApp app) => app.Input("ZoomSlider");

    private static double Position(AutomationElement slider) => slider.Patterns.RangeValue.Pattern.Value.Value;

    private static string InputText(AutomationElement input) => input.Patterns.Value.Pattern.Value.Value;

    /// <summary>ステータスバーの倍率の操作のボタン（UI Automation の名前で探す）</summary>
    private static AutomationElement Button(WebDezaApp app, string name)
    {
        // 倍率の操作をまとめた StackPanel（ZoomArea）は UI Automation に出ないので、ステータスバーから探す
        var bar = app.Main.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.StatusBar))
            ?? throw new InvalidOperationException("ステータスバーが無い");
        return bar.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Button).And(cf.ByName(name)))
            ?? throw new InvalidOperationException("ステータスバーのボタンが無い: " + name);
    }

    /// <summary>入力欄に文字を入れて Enter を押し、表示が落ち着くまで待つ</summary>
    private static void Enter(WebDezaApp app, AutomationElement input, string text)
    {
        app.Driver.EnterValue(input, text);
        Thread.Sleep(300);
    }
}
