using System.Text.Json;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using WebDeza.UiTests.Infrastructure;

namespace WebDeza.UiTests.Scenarios;

/// <summary>
/// T25 設定の管理（設計書 6.4・6.5・F-17。実装計画書 22-6）。既定値に戻す・保存のプリセット・フィルターのプリセット・
/// 書き出しと読み込みのうち、自動で判定できるもの。画面の文字は日本語だけで確かめる（英語の画面は人が確かめる）
/// </summary>
[Collection(UiCollection.Name)]
public sealed class T25SettingsTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static string Sample => UiTestEnvironment.Image("formats", "sample.jpg");

    private static string SamplePng => UiTestEnvironment.Image("formats", "sample.png");

    [UiFact]
    [Trait("No", "T25")]
    public void T25_ResetExportSettings_BackToJpegQuality85()
    {
        var app = OpenInWebDeza(Sample);

        // JPEG・品質 60・背景色 黒で保存して、保存の設定を変えておく
        var dialog = ExportDialog.Open(app);
        dialog.EnterQuality(60);
        dialog.ClickSwatch("#000000");
        dialog.WaitSizeReady();
        bool saved = dialog.SaveNewFile() is not null;
        dialog = ExportDialog.Open(app);
        string before = ExportValues(dialog);
        dialog.Cancel();
        Check.That("T25 JPEG・品質 60・背景色 黒で保存する → 次に開くと JPEG・60・#000000", saved && before == "JPEG・60・#000000", before);

        app.Driver.Menu("ファイル", "設定", "既定値に戻す");
        var reset = app.Driver.WaitDialog("既定値に戻す");
        Thread.Sleep(400);
        var boxes = CheckBoxes(reset);
        var accept = AppDriver.ById(reset, "AcceptButton") ?? throw new InvalidOperationException("［既定値に戻す］が無い");
        string names = string.Join(" / ", boxes.Select(b => b.Name));
        bool allOff = boxes.All(b => !AppDriver.IsOn(b)) && !accept.IsEnabled;
        Check.That("T25 ［ファイル］→［設定］→［既定値に戻す…］ → 6 つのまとまりが並び、最初はすべてオフで［既定値に戻す］は無効",
            names == "ウィンドウの位置と大きさ / 出力先と「開く」のフォルダ / 保存の設定 / 選択範囲の比率 / 保存のプリセット / フィルターのプリセット" && allOff,
            $"{names} ／ すべてオフ・無効 {allOff}");

        AppDriver.Toggle(boxes.Single(b => b.Name == "保存の設定"));
        Waits.Until(() => accept.IsEnabled, TimeSpan.FromSeconds(3));
        AppDriver.Invoke(accept);
        bool closed = Waits.Until(() => !app.Driver.IsOpen(reset), TimeSpan.FromSeconds(5));
        bool status = app.WaitStatus(s => s.Contains("設定を既定値に戻しました: 保存の設定"), TimeSpan.FromSeconds(5));
        Check.That("T25 「保存の設定」だけを選んで［既定値に戻す］ → 閉じて M33「設定を既定値に戻しました: 保存の設定」", closed && status, app.Status());

        dialog = ExportDialog.Open(app);
        string after = ExportValues(dialog);
        string folder = dialog.OutputFolder();
        dialog.Cancel();
        Check.That("T25 保存のダイアログを開く → JPEG・品質 85・背景色 #FFFFFF に戻っている。出力先は変わらない",
            after == "JPEG・85・#FFFFFF" && folder == UiTestEnvironment.OutputFolder, $"{after} ／ {folder}");
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T25")]
    public void T25_ExportPreset_SaveRecallAndDelete()
    {
        var app = OpenInWebDeza(Sample);
        var dialog = ExportDialog.Open(app);
        var combo = dialog.Element("PresetCombo");
        bool empty = AppDriver.ComboItems(combo).Count == 0 && !dialog.Element("DeletePresetButton").IsEnabled;
        Check.That("T25 保存のダイアログを開く → プリセットの選択欄は空で、［削除］は無効", empty);

        dialog.EnterQuality(60);
        dialog.ClickSwatch("#000000");
        AppDriver.Invoke(dialog.Element("SavePresetButton"));
        string label = EnterName(app, "保存のプリセットを保存", "Web 用");
        Thread.Sleep(400);
        string selected = AppDriver.ComboText(combo);
        Check.That("T25 品質 60・背景色 黒にして［保存…］ → 「保存のプリセットを保存」で名前「Web 用」を入れて［OK］ → 選択欄が「Web 用」",
            label == "プリセットの名前" && selected == "Web 用", $"{label} ／ {selected}");

        var preset = (JsonNode.Parse(File.ReadAllText(WebDezaSettings.FilePath))?["ExportPresets"] as JsonArray)?.FirstOrDefault();
        string stored = preset is null ? "（無い）"
            : $"{preset["Name"]}・{preset["FormatId"]}・{preset["Options"]?["quality"]}・{preset["Background"]}";
        Check.That("T25 保存したらすぐに設定ファイルに書く（名前・形式・品質・背景色）", stored == "Web 用・jpeg・60・#000000", stored);

        dialog.SelectFormat("PNG");
        string afterChange = AppDriver.ComboText(combo);
        Check.That("T25 形式を PNG に変える → 選択欄が空になる", afterChange == "", afterChange);
        dialog.Cancel();

        // ［キャンセル］で閉じたので、保存の設定は JPEG・品質 85・白のまま。プリセットを選ぶと、その値になる
        dialog = ExportDialog.Open(app);
        combo = dialog.Element("PresetCombo");
        string reopened = ExportValues(dialog);
        app.Driver.SelectCombo(combo, "Web 用", dialog.Window);
        dialog.WaitSizeReady();
        string recalled = ExportValues(dialog);
        Check.That("T25 ダイアログを開き直す → JPEG・85・白。選択欄で「Web 用」を選ぶ → JPEG・品質 60・背景色 #000000 になる",
            reopened == "JPEG・85・#FFFFFF" && recalled == "JPEG・60・#000000", $"{reopened} → {recalled}");

        AppDriver.Invoke(dialog.Element("DeletePresetButton"));
        string m35 = app.Driver.AnswerMessageBox("はい");
        Thread.Sleep(400);
        var left = AppDriver.ComboItems(combo);
        string valuesAfterDelete = ExportValues(dialog);
        Check.That("T25 ［削除］ → M35「プリセット「Web 用」を削除しますか？」。［はい］で消え、値はそのまま",
            m35 == "プリセット「Web 用」を削除しますか？" && left.Count == 0 && valuesAfterDelete == "JPEG・60・#000000",
            $"{Flat(m35)} ／ 残り {left.Count} 件 ／ {valuesAfterDelete}");
        dialog.Cancel();
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T25")]
    public void T25_FilterPreset_ChangesValuesAndPreview()
    {
        var app = OpenInWebDeza(SamplePng);
        var original = app.CaptureCanvas();
        app.Driver.Menu("フィルター", "ぼかし");
        Thread.Sleep(400);
        var section = app.FilterSection();
        var combo = AppDriver.ById(section, "FilterPresetCombo") ?? throw new InvalidOperationException("フィルターのプリセットの選択欄が無い");
        var radius = app.FilterParameter("半径");

        WebDezaApp.SetSlider(radius, 7);
        Thread.Sleep(300);
        AppDriver.Invoke(AppDriver.ById(section, "FilterSavePresetButton") ?? throw new InvalidOperationException("［保存…］が無い"));
        EnterName(app, "フィルターのプリセットを保存", "少しぼかす");
        Thread.Sleep(400);
        string selected = AppDriver.ComboText(combo);
        Check.That("T25 ぼかしの半径を 7 にして［保存…］ → 名前「少しぼかす」で保存 → 選択欄が「少しぼかす」", selected == "少しぼかす", selected);

        AppDriver.Invoke(AppDriver.ById(section, "FilterResetButton") ?? throw new InvalidOperationException("［リセット］が無い"));
        var afterReset = app.SettleAndCapture();
        double resetValue = WebDezaApp.SliderValue(radius);
        string afterResetText = AppDriver.ComboText(combo);
        Check.That("T25 ［リセット］ → 半径が 0 に戻り、選択欄が空になり、プレビューが消える",
            resetValue == 0 && afterResetText == "" && Pixels.PixelDiff(original, afterReset) < 0.3,
            $"半径 {resetValue} ／ 選択欄「{afterResetText}」 ／ 元との差 {Pixels.PixelDiff(original, afterReset):F2}");

        app.Driver.SelectCombo(combo, "少しぼかす");
        var recalled = app.SettleAndCapture(900);
        double recalledValue = WebDezaApp.SliderValue(radius), diff = Pixels.PixelDiff(original, recalled);
        Check.That("T25 選択欄で「少しぼかす」を選ぶ → 半径が 7 になり、プレビューが出る（画像はまだ変わらない）",
            recalledValue == 7 && diff > 0.5 && !app.IsDirty(), $"半径 {recalledValue} ／ 元との差 {diff:F2} ／ {app.ActiveDocumentTitle()}");

        var filterCombo = AppDriver.ById(section, "FilterCombo") ?? throw new InvalidOperationException("フィルターの一覧が無い");
        app.Driver.SelectCombo(filterCombo, "モザイク");
        Thread.Sleep(400);
        var mosaic = AppDriver.ComboItems(combo);
        app.Driver.SelectCombo(filterCombo, "ぼかし");
        Thread.Sleep(400);
        var blur = AppDriver.ComboItems(combo);
        Check.That("T25 フィルターを「モザイク」にする → 選択欄にぼかしのプリセットは出ない。「ぼかし」に戻すと出る",
            mosaic.Count == 0 && blur.SequenceEqual(["少しぼかす"]), $"モザイク [{string.Join(",", mosaic)}] ／ ぼかし [{string.Join(",", blur)}]");

        var stored = (JsonNode.Parse(File.ReadAllText(WebDezaSettings.FilePath))?["FilterPresets"] as JsonArray)?.FirstOrDefault();
        string text = stored is null ? "（無い）" : $"{stored["Name"]}・{stored["FilterId"]}・{stored["Values"]?["radius"]}";
        Check.That("T25 設定ファイルに書かれている（名前・フィルターの Id・値）", text == "少しぼかす・blur・7", text);
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T25")]
    public void T25_ExportAndImport_SelectedCategoriesOnly()
    {
        // 保存の設定を PNG にし、2 つのプリセットを 1 件ずつ入れた設定で起動する
        WebDezaSettings.Reset();
        UiSession.ClearOutput();
        var settings = JsonNode.Parse(File.ReadAllText(WebDezaSettings.FilePath))!.AsObject();
        settings["Export"]!["FormatId"] = "png";
        settings["ExportPresets"] = JsonNode.Parse("""
            [{"Name":"Web 用","FormatId":"jpeg","Options":{"quality":60},"UseSizeLimit":false,"SizeLimitKB":300,"Background":"#000000"}]
            """);
        settings["FilterPresets"] = JsonNode.Parse("""[{"Name":"少しぼかす","FilterId":"blur","Values":{"radius":3}}]""");
        File.WriteAllText(WebDezaSettings.FilePath, settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        var app = LaunchAnotherWebDeza(Sample);
        Waits.Until(() => app.DocumentTitles().Count == 1, TimeSpan.FromSeconds(30));
        Thread.Sleep(800);

        // 書き出し
        string folder = FreshFolder("T25-transfer");
        string path = Path.Combine(folder, "exported.json");
        app.Driver.Menu("ファイル", "設定", "書き出し");
        var save = Waits.For(app.Driver.FindFileDialog, TimeSpan.FromSeconds(10), "設定の書き出しのダイアログ");
        Thread.Sleep(600);
        string saveTitle = save.Name, initialName = AppDriver.GetValue(AppDriver.FileNameEdit(save));
        app.Driver.FileDialogEnter(save, path);
        Waits.Until(() => app.Driver.FindFileDialog() is null, TimeSpan.FromSeconds(5));
        bool exportedStatus = app.WaitStatus(s => s.Contains("設定を書き出しました: exported.json"), TimeSpan.FromSeconds(5));
        Check.That("T25 ［ファイル］→［設定］→［書き出し…］ → 「設定の書き出し」で、名前の初めは webDeza-settings_{今日}.json。保存すると M40",
            saveTitle == "設定の書き出し" && initialName == $"webDeza-settings_{DateTime.Now:yyyyMMdd}.json" && exportedStatus,
            $"{saveTitle} ／ {initialName} ／ {app.Status()}");

        var file = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))?.AsObject() : null;
        var keys = file?.Select(p => p.Key).ToList() ?? [];
        Check.That("T25 書き出したファイル → 先頭が Format（webDeza-settings）と Version（1）。ウィンドウと言語は無く、プリセットが入る",
            file is not null && keys.Take(2).SequenceEqual(["Format", "Version"]) && (string?)file["Format"] == "webDeza-settings" && (int?)file["Version"] == 1
            && !keys.Contains("Language") && !keys.Contains("WindowLeft") && !keys.Contains("ExportDialogWidth")
            && (string?)file["ExportPresets"]?[0]?["Name"] == "Web 用" && (string?)file["FilterPresets"]?[0]?["Name"] == "少しぼかす",
            string.Join(",", keys));

        // 保存の設定と 2 つのプリセットを既定値に戻す
        app.Driver.Menu("ファイル", "設定", "既定値に戻す");
        var reset = app.Driver.WaitDialog("既定値に戻す");
        Thread.Sleep(400);
        foreach (var box in CheckBoxes(reset).Where(b => b.Name is "保存の設定" or "保存のプリセット" or "フィルターのプリセット"))
            AppDriver.Toggle(box);
        AppDriver.Invoke(AppDriver.ById(reset, "AcceptButton")!);
        Waits.Until(() => !app.Driver.IsOpen(reset), TimeSpan.FromSeconds(5));
        var dialog = ExportDialog.Open(app);
        string resetValues = AppDriver.ComboText(dialog.FormatCombo);
        int resetPresets = AppDriver.ComboItems(dialog.Element("PresetCombo")).Count;
        dialog.Cancel();
        Check.That("T25 保存の設定と 2 つのプリセットを既定値に戻す → JPEG で、プリセットが無い", resetValues == "JPEG" && resetPresets == 0,
            $"{resetValues} ／ {resetPresets} 件");

        // 読み込み（保存のプリセットだけ外す）
        app.Driver.Menu("ファイル", "設定", "読み込み");
        var open = Waits.For(app.Driver.FindFileDialog, TimeSpan.FromSeconds(10), "設定の読み込みのダイアログ");
        Thread.Sleep(600);
        string openTitle = open.Name;
        app.Driver.FileDialogEnter(open, path);
        var import = app.Driver.WaitDialog("設定の読み込み", TimeSpan.FromSeconds(20));
        Thread.Sleep(400);
        var boxes = CheckBoxes(import);
        string names = string.Join(" / ", boxes.Select(b => b.Name));
        bool allOn = boxes.All(AppDriver.IsOn);
        string accept = AppDriver.ById(import, "AcceptButton")?.Name ?? "";
        Check.That("T25 ［読み込み…］ → 「設定の読み込み」でファイルを選ぶ → ウィンドウ以外の 5 つのまとまりが、すべてオンで並ぶ。ボタンは［読み込む］",
            openTitle == "設定の読み込み" && names == "出力先と「開く」のフォルダ / 保存の設定 / 選択範囲の比率 / 保存のプリセット / フィルターのプリセット"
            && allOn && accept == "読み込む", $"{openTitle} ／ {names} ／ すべてオン {allOn} ／ {accept}");

        AppDriver.Toggle(boxes.Single(b => b.Name == "保存のプリセット"));
        AppDriver.Invoke(AppDriver.ById(import, "AcceptButton")!);
        Waits.Until(() => !app.Driver.IsOpen(import), TimeSpan.FromSeconds(5));
        bool importedStatus = app.WaitStatus(
            s => s.Contains("設定を読み込みました: 出力先と「開く」のフォルダ、保存の設定、選択範囲の比率、フィルターのプリセット"), TimeSpan.FromSeconds(5));
        Check.That("T25 「保存のプリセット」を外して［読み込む］ → M38 に、選んだまとまりだけが並ぶ", importedStatus, app.Status());

        dialog = ExportDialog.Open(app);
        string format = AppDriver.ComboText(dialog.FormatCombo);
        int exportPresets = AppDriver.ComboItems(dialog.Element("PresetCombo")).Count;
        dialog.Cancel();
        app.Driver.Menu("フィルター", "ぼかし");
        Thread.Sleep(400);
        var filterPresets = AppDriver.ComboItems(AppDriver.ById(app.FilterSection(), "FilterPresetCombo")!);
        Check.That("T25 読み込んだ後 → 保存の設定は PNG、フィルターのプリセット「少しぼかす」が出る。選ばなかった保存のプリセットは無いまま",
            format == "PNG" && filterPresets.SequenceEqual(["少しぼかす"]) && exportPresets == 0,
            $"{format} ／ フィルター [{string.Join(",", filterPresets)}] ／ 保存のプリセット {exportPresets} 件");
        Check.AssertAll();
    }

    /// <summary>保存のダイアログの形式・品質・背景色（例「JPEG・85・#FFFFFF」）</summary>
    private static string ExportValues(ExportDialog dialog) =>
        $"{AppDriver.ComboText(dialog.FormatCombo)}・{dialog.QualityText()}・{dialog.BackgroundText()}";

    /// <summary>まとまりを選ぶダイアログのチェックボックス（並びの順）</summary>
    private static List<AutomationElement> CheckBoxes(AutomationElement dialog) =>
        AppDriver.AllByType(dialog, ControlType.CheckBox).ToList();

    /// <summary>名前を入れるダイアログ（タイトルが title）を待ち、名前を入れて［OK］を押す。項目名を返す</summary>
    private static string EnterName(WebDezaApp app, string title, string name)
    {
        var dialog = app.Driver.WaitDialog(title);
        Thread.Sleep(300);
        string label = AppDriver.ById(dialog, "LabelText")?.Name ?? "";
        AppDriver.SetValue(AppDriver.ById(dialog, "NameInput") ?? throw new InvalidOperationException("名前の入力欄が無い"), name);
        var ok = AppDriver.ById(dialog, "OkButton") ?? throw new InvalidOperationException("［OK］が無い");
        Waits.Until(() => ok.IsEnabled, TimeSpan.FromSeconds(3));
        AppDriver.Invoke(ok);
        Waits.Until(() => !app.Driver.IsOpen(dialog), TimeSpan.FromSeconds(5));
        return label;
    }

    private static string Flat(string text) => text.Replace("\n", " ⏎ ");
}
