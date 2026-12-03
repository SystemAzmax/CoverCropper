using System.Diagnostics;
using FlaUI.Core.Definitions;
using FlaUI.Core.WindowsAPI;
using WebDeza.UiTests.Infrastructure;

namespace WebDeza.UiTests.Scenarios;

/// <summary>
/// T11 フィルター（設計書 6.4・6.5）。プレビューと適用、選択範囲だけにかけること、プレビューの終わり、大きな画像。
/// 画素で比べるので、可逆の formats\sample.png（1200×900）を使う
/// </summary>
[Collection(UiCollection.Name)]
public sealed class T11FilterTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static string SamplePng => UiTestEnvironment.Image("formats", "sample.png");

    [UiFact]
    [Trait("No", "T11")]
    public void T11_WholeImage_PreviewApplyAdjustAndReset()
    {
        var app = OpenInWebDeza(SamplePng);
        var original = app.CaptureCanvas();

        app.Driver.Menu("フィルター", "ぼかし");
        Thread.Sleep(400);
        var section = app.FilterSection();
        bool expanded = section.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value == ExpandCollapseState.Expanded;
        var filterCombo = AppDriver.ById(section, "FilterCombo") ?? throw new InvalidOperationException("フィルターの一覧が無い");
        string filterName = AppDriver.ComboText(filterCombo), target = Target(section);
        Check.That("T11 ［フィルター］→［ぼかし…］ → 編集パネルの「フィルター」が開き、「ぼかし」になる。「対象: 画像全体」",
            expanded && filterName == "ぼかし" && target == "対象: 画像全体", $"開いている {expanded} ／ {filterName} ／ {target}");
        var radius = app.FilterParameter("半径");
        var apply = AppDriver.ById(section, "FilterApplyButton") ?? throw new InvalidOperationException("［適用］が無い");
        Check.That("T11 値が既定値（半径 0）のとき → ［適用］が無効", WebDezaApp.SliderValue(radius) == 0 && !apply.IsEnabled);

        var previews = new List<Pixels>();
        foreach (var value in new[] { 3.0, 6, 10 })
        {
            WebDezaApp.SetSlider(radius, value);
            previews.Add(app.SettleAndCapture(900));
        }
        double d1 = Pixels.PixelDiff(original, previews[0]), d2 = Pixels.PixelDiff(previews[0], previews[1]), d3 = Pixels.PixelDiff(previews[1], previews[2]);
        SaveShot(previews[2], "T11_preview_radius10");
        Check.That("T11 半径のスライダーを動かす → プレビューが追いかけて変わる。画像はまだ変わらない（* が付かない）",
            d1 > 0.5 && d2 > 0.3 && d3 > 0.3 && !app.IsDirty(), $"差 {d1:F2} / {d2:F2} / {d3:F2} ／ {app.ActiveDocumentTitle()}");

        AppDriver.Invoke(apply);
        Waits.Until(app.IsDirty, TimeSpan.FromSeconds(10));
        var applied = app.SettleAndCapture();
        double toPreview = Pixels.PixelDiff(applied, previews[2]), toOriginal = Pixels.PixelDiff(applied, original);
        Check.That("T11 ［適用］ → 画像にぼかしがかかり、* が付き、半径が 0 に戻る（見た目はプレビューと同じ）",
            app.IsDirty() && WebDezaApp.SliderValue(radius) == 0 && toPreview < 0.5 && toOriginal > 0.3,
            $"{app.ActiveDocumentTitle()} ／ 半径 {WebDezaApp.SliderValue(radius)} ／ プレビューとの差 {toPreview:F2} ／ 元との差 {toOriginal:F2}");

        app.Driver.SelectCombo(filterCombo, "色相・彩度調整");
        Thread.Sleep(400);
        WebDezaApp.SetSlider(app.FilterParameter("彩度"), -100);
        var gray = app.SettleAndCapture();
        SaveShot(gray, "T11_saturation_minus100");

        app.Driver.SelectCombo(filterCombo, "明度・コントラスト調整");
        Thread.Sleep(400);
        var brightness = app.FilterParameter("明度");
        var contrast = app.FilterParameter("コントラスト");
        WebDezaApp.SetSlider(brightness, 30);
        var withBrightness = app.SettleAndCapture();
        WebDezaApp.SetSlider(contrast, 30);
        var withContrast = app.SettleAndCapture();
        Check.That("T11 「明度・コントラスト調整」で明度・コントラストを変える → プレビューが変わる。「色相・彩度調整」の彩度 −100 で白黒になる",
            Pixels.PixelDiff(applied, withBrightness) > 1 && Pixels.PixelDiff(withBrightness, withContrast) > 1 && gray.Chroma() < 3 && applied.Chroma() > 20,
            $"差 {Pixels.PixelDiff(applied, withBrightness):F1} / {Pixels.PixelDiff(withBrightness, withContrast):F1} ／ 彩度 前 {applied.Chroma():F1} 後 {gray.Chroma():F1}");

        var thumb = AppDriver.ById(WebDezaApp.ParameterSlider(contrast), "Thumb") ?? throw new InvalidOperationException("スライダーのつまみが無い");
        Pointer.DoubleClick(Pointer.Center(thumb.BoundingRectangle));
        Waits.Until(() => WebDezaApp.SliderValue(contrast) == 0, TimeSpan.FromSeconds(3)); // 通しで実行して重いときは、戻るのが遅れる
        Thread.Sleep(400);
        double contrastAfter = WebDezaApp.SliderValue(contrast), brightnessAfter = WebDezaApp.SliderValue(brightness);
        bool onlyContrast = contrastAfter == 0 && brightnessAfter == 30;
        AppDriver.Invoke(AppDriver.ById(section, "FilterResetButton") ?? throw new InvalidOperationException("［リセット］が無い"));
        var afterReset = app.SettleAndCapture();
        double resetDiff = Pixels.PixelDiff(afterReset, applied);
        Check.That("T11 スライダーをダブルクリック → その値だけ既定値に戻る。［リセット］ → すべて既定値に戻り、プレビューが消える",
            onlyContrast && WebDezaApp.SliderValue(brightness) == 0 && WebDezaApp.SliderValue(contrast) == 0 && resetDiff < 0.3,
            $"ダブルクリックの後 明度 {brightnessAfter}・コントラスト {contrastAfter} ／ リセット後の、適用後の絵との差 {resetDiff:F2}");
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T11")]
    public void T11_Selection_PreviewFollowsRangeAndApplyChangesOnlyInside()
    {
        var app = OpenInWebDeza(SamplePng);
        app.Driver.Menu("フィルター", "ぼかし");
        Thread.Sleep(400);
        var section = app.FilterSection();

        app.SetSelection(300, 200, 400, 300);
        WebDezaApp.SetSlider(app.FilterParameter("半径"), 15);
        var first = app.SettleAndCapture(1000);
        string target = Target(section);
        Check.That("T11 選択範囲を作ってから、ぼかしの半径を大きくする → 「対象: 選択範囲」", target == "対象: 選択範囲", target);

        app.Driver.EnterValue(app.Input("SelectionXInput"), "500");
        var moved = app.SettleAndCapture(1000);
        double movedDiff = Pixels.PixelDiff(first, moved);
        Check.That("T11 プレビュー中に選択範囲を動かす → 新しい範囲でプレビューし直す",
            movedDiff > 0.2 && app.SelectionInStatus() == new Rectangle(500, 200, 400, 300), $"差 {movedDiff:F2} ／ {app.Status()}");

        AppDriver.Invoke(AppDriver.ById(section, "FilterApplyButton") ?? throw new InvalidOperationException("［適用］が無い"));
        Waits.Until(app.IsDirty, TimeSpan.FromSeconds(10));
        Thread.Sleep(800);
        string? file = app.Save("PNG");
        if (Check.That("T11 選択範囲にかけた画像を保存できる", file is not null))
        {
            // 保存した PNG と、元の PNG を画素で比べる（範囲は (500, 200) 400×300）
            var before = Pixels.Load(SamplePng);
            var after = Pixels.Load(file!);
            double inside = Pixels.RegionDiff(before, after, 500, 200, 900, 500);
            double outside = Pixels.RegionDiff(before, after, 0, 0, 1200, 200) + Pixels.RegionDiff(before, after, 0, 500, 1200, 900)
                + Pixels.RegionDiff(before, after, 0, 200, 500, 500) + Pixels.RegionDiff(before, after, 900, 200, 1200, 500);
            double border = Pixels.RegionDiff(before, after, 495, 195, 500, 505) + Pixels.RegionDiff(before, after, 900, 195, 905, 505)
                + Pixels.RegionDiff(before, after, 495, 195, 905, 200) + Pixels.RegionDiff(before, after, 495, 500, 905, 505);
            Check.That("T11 ［適用］ → 範囲の中だけが変わり、範囲の外は変わらない（境目のすぐ外側にも色がにじまない）",
                inside > 1 && outside == 0 && border == 0, $"中の差 {inside:F2} ／ 外の差 {outside:F3} ／ 境目の外 5 px の差 {border:F3}");
        }
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T11")]
    public void T11_PreviewEnds_OnSwitchImageOtherFilterAndRotate()
    {
        var app = OpenInWebDeza(SamplePng, UiTestEnvironment.Image("formats", "sample.jpg"));
        app.ActivateDocument("sample.png");
        app.Driver.Menu("フィルター", "ぼかし");
        Thread.Sleep(400);
        var filterCombo = AppDriver.ById(app.FilterSection(), "FilterCombo") ?? throw new InvalidOperationException("フィルターの一覧が無い");
        app.FocusOutOfInputs();
        var plain = app.SettleAndCapture();

        WebDezaApp.SetSlider(app.FilterParameter("半径"), 10);
        var preview = app.SettleAndCapture();
        app.ActivateDocument("sample.jpg");
        Thread.Sleep(500);
        app.ActivateDocument("sample.png");
        var afterSwitch = app.SettleAndCapture();
        bool endsOnSwitch = Pixels.PixelDiff(preview, plain) > 0.3 && Pixels.PixelDiff(afterSwitch, plain) < 0.2;

        WebDezaApp.SetSlider(app.FilterParameter("半径"), 10);
        app.SettleAndCapture();
        app.Driver.SelectCombo(filterCombo, "明度・コントラスト調整");
        var afterOther = app.SettleAndCapture();
        bool endsOnOther = Pixels.PixelDiff(afterOther, plain) < 0.2;

        app.Driver.SelectCombo(filterCombo, "ぼかし");
        WebDezaApp.SetSlider(app.FilterParameter("半径"), 10);
        app.SettleAndCapture();
        app.Shortcut(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_R);
        app.WaitStatus(s => s.Contains("画像: 900×1200"), TimeSpan.FromSeconds(5));
        app.Driver.Menu("編集", "元に戻す");
        app.WaitStatus(s => s.Contains("画像: 1200×900"), TimeSpan.FromSeconds(5));
        var afterRotate = app.SettleAndCapture();
        bool endsOnRotate = Pixels.PixelDiff(afterRotate, plain) < 0.2;

        Check.That("T11 プレビュー中に、ほかの画像に切り替える・ほかのフィルターを選ぶ・回転する → プレビューが消える",
            endsOnSwitch && endsOnOther && endsOnRotate,
            $"切り替え {endsOnSwitch}（{Pixels.PixelDiff(afterSwitch, plain):F2}） ／ ほかのフィルター {endsOnOther}（{Pixels.PixelDiff(afterOther, plain):F2}） ／ 回転 {endsOnRotate}（{Pixels.PixelDiff(afterRotate, plain):F2}）");
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T11")]
    public void T11_LargeImage_PreviewMatchesAppliedAndShowsWaitCursor()
    {
        var app = OpenInWebDeza(UiTestEnvironment.Image("large", "large_8000x6000.jpg"));
        app.Driver.Menu("フィルター", "ぼかし");
        var section = app.FilterSection();
        WebDezaApp.SetSlider(app.FilterParameter("半径"), 20);
        var preview = app.SettleAndCapture(4000);
        SaveShot(preview, "T11_large_preview");

        // 適用の間のカーソルを見るため、マウスをキャンバスの上に置いておく
        Pointer.MoveTo(app.CanvasPoint(0.5, 0.5));
        var apply = AppDriver.ById(section, "FilterApplyButton") ?? throw new InvalidOperationException("［適用］が無い");
        var watch = Stopwatch.StartNew();
        var invoke = Task.Run(() => AppDriver.InvokeNow(apply));
        bool sawWait = false;
        while (watch.Elapsed < TimeSpan.FromSeconds(60) && !SafeIsDirty(app))
        {
            sawWait |= Pointer.IsBusyCursor(Pointer.CurrentCursor());
            Thread.Sleep(50);
        }
        double seconds = watch.Elapsed.TotalSeconds;
        invoke.Wait(TimeSpan.FromSeconds(5));

        // キャンバスの外（メインウィンドウのタイトルバーの中ほど）にマウスを動かしてから取り込む
        var main = app.Main.BoundingRectangle;
        Pointer.MoveTo(new Point(main.X + main.Width / 2, main.Y + 15));
        var applied = app.SettleAndCapture(1500);
        SaveShot(applied, "T11_large_applied");
        double diff = Pixels.PixelDiff(preview, applied);
        Check.Note($"8000×6000 の半径 20 の適用: {seconds:F1} 秒（判定しない）");
        Check.That("T11 large_8000x6000.jpg で、半径 20 のプレビュー（全体表示）と適用の後の見た目がほぼ同じ。適用の間は待機カーソル",
            diff < 1.5 && sawWait, $"差 {diff:F2} ／ 待機カーソル {sawWait}");
        Check.AssertAll();
    }

    // ---------------------------------------------------------------- モザイクとネガポジ反転（実装計画書 14-3）

    /// <summary>モザイクとネガポジ反転をかける選択範囲（sample.png は 1200×900）。モザイクのブロックで割り切れる大きさ</summary>
    private static readonly Rectangle FilterRange = new(300, 180, 320, 240);

    /// <summary>モザイクのブロックの大きさ（全体表示で縮んでも、ブロックの中を比べられるように大きめにする）</summary>
    private const int MosaicBlock = 80;

    /// <summary>
    /// キャンバスで選択範囲の枠と取っ手が描かれる分（画面の px）。範囲の外を比べるときは、この分だけ広げて除き、
    /// 範囲の中を比べるときは、この分だけ内側だけを見る
    /// </summary>
    private const int FrameMargin = 12;

    [UiFact]
    [Trait("No", "T11")]
    public void T11_Mosaic_SelectionBecomesSolidBlocks_AndOutsideDoesNotChange()
    {
        var app = OpenInWebDeza(SamplePng);
        app.Driver.Menu("フィルター", "モザイク");
        Thread.Sleep(400);
        var section = app.FilterSection();
        var filterCombo = AppDriver.ById(section, "FilterCombo") ?? throw new InvalidOperationException("フィルターの一覧が無い");
        string filterName = AppDriver.ComboText(filterCombo);
        var size = app.FilterParameter("ブロックの大きさ");
        var apply = AppDriver.ById(section, "FilterApplyButton") ?? throw new InvalidOperationException("［適用］が無い");
        Check.That("T11 ［フィルター］→［モザイク…］ → 編集パネルの「フィルター」が「モザイク」になる。ブロックの大きさ 1（既定値）では［適用］が無効",
            filterName == "モザイク" && WebDezaApp.SliderValue(size) == 1 && !apply.IsEnabled,
            $"{filterName} ／ ブロックの大きさ {WebDezaApp.SliderValue(size)} ／ ［適用］ {apply.IsEnabled}");

        app.SetSelection(FilterRange.X, FilterRange.Y, FilterRange.Width, FilterRange.Height);
        var before = app.SettleAndCapture();
        WebDezaApp.SetSlider(size, MosaicBlock);
        var preview = app.SettleAndCapture(1000);
        SaveShot(preview, "T11_mosaic_preview");
        bool previewClean = !app.IsDirty();

        AppDriver.Invoke(apply);
        Waits.Until(app.IsDirty, TimeSpan.FromSeconds(10));
        var applied = app.SettleAndCapture();
        SaveShot(applied, "T11_mosaic_applied");
        string undo = app.UndoHeader();

        if (!Check.That("T11 キャンバスに画像が見える", before.ContentBounds() is not null))
        {
            Check.AssertAll();
            return;
        }
        var content = before.ContentBounds()!.Value;
        var range = Pixels.MapImageRect(content, 1200, 900, FilterRange);
        string Describe(Pixels shot, out bool ok)
        {
            double outside = Pixels.OutsideDiff(before, shot, range, FrameMargin);
            double inside = Pixels.RegionDiff(before, shot, range.Left, range.Top, range.Right, range.Bottom);
            int spread = MosaicBlockSpread(shot, content);
            ok = outside == 0 && inside > 1 && spread <= 2;
            return $"外の差 {outside:F3} ／ 中の差 {inside:F2} ／ ブロックの中のばらつき {spread}";
        }

        string previewDetail = Describe(preview, out bool previewOk);
        Check.That("T11 選択範囲で、ブロックの大きさを 80 にする → 範囲の中がブロックごとに単色のプレビューになり、範囲の外は変わらない。画像はまだ変わらない",
            previewOk && previewClean, $"{previewDetail} ／ * なし {previewClean}");
        string appliedDetail = Describe(applied, out bool appliedOk);
        double toPreview = Pixels.PixelDiff(applied, preview);
        Check.That("T11 ［適用］ → 範囲の中がブロックごとに単色になり、範囲の外は変わらない（見た目はプレビューと同じ）。「元に戻す: モザイク」",
            appliedOk && toPreview < 0.5 && AppDriver.Norm(undo).StartsWith("元に戻す: モザイク") && WebDezaApp.SliderValue(size) == 1,
            $"{appliedDetail} ／ プレビューとの差 {toPreview:F2} ／ {undo} ／ ブロックの大きさ {WebDezaApp.SliderValue(size)}");
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T11")]
    public void T11_Invert_MenuAndCtrlI_ApplyImmediately()
    {
        var app = OpenInWebDeza(SamplePng);

        // メニュー［フィルター］: 利用者が挙げた順。作ったものは有効で、パラメーターの無いものは「…」なし
        string[] expectedMenu =
        [
            "ぼかし…", "明度・コントラスト調整…", "ガンマ・レベル補正…", "色相・彩度調整…", "シャープ…", "セピア調", "グレイスケール",
            "ネガポジ反転", "エンボス", "CG原画調変換", "レンガ模様…", "ラスタ効果…", "モザイク…", "カラー合成…", "ノイズ除去…", "エッジ抽出",
        ];
        string[] expectedEnabled = ["ぼかし…", "明度・コントラスト調整…", "ガンマ・レベル補正…", "色相・彩度調整…", "シャープ…", "セピア調", "グレイスケール", "ネガポジ反転", "エンボス", "CG原画調変換", "レンガ模様…", "ラスタ効果…", "モザイク…", "カラー合成…", "ノイズ除去…", "エッジ抽出"];
        var items = app.Driver.MenuItems("フィルター");
        Check.That("T11 メニュー［フィルター］ → 利用者が挙げた順に並び、作ったもの（パラメーターの無いものは「…」なし）が有効。タイリングは無い",
            items.Select(i => i.Name).SequenceEqual(expectedMenu) && items.Where(i => i.Enabled).Select(i => i.Name).SequenceEqual(expectedEnabled),
            string.Join(" / ", items.Select(i => i.Enabled ? i.Name : $"({i.Name})")));

        // メニューで、選択範囲にかける
        app.SetSelection(FilterRange.X, FilterRange.Y, FilterRange.Width, FilterRange.Height);
        var before = app.SettleAndCapture();
        app.Driver.Menu("フィルター", "ネガポジ反転");
        Waits.Until(app.IsDirty, TimeSpan.FromSeconds(10));
        var inverted = app.SettleAndCapture();
        SaveShot(inverted, "T11_invert_selection");
        string undo = app.UndoHeader();
        var content = before.ContentBounds();
        if (!Check.That("T11 キャンバスに画像が見える", content is not null))
        {
            Check.AssertAll();
            return;
        }
        var bounds = content!.Value;
        var range = Pixels.MapImageRect(bounds, 1200, 900, FilterRange);
        double inside = Pixels.InvertedDiff(inverted, before, Rectangle.Inflate(range, -FrameMargin, -FrameMargin));
        double outside = Pixels.OutsideDiff(before, inverted, range, FrameMargin);
        Check.That("T11 選択範囲を作り、［フィルター］→［ネガポジ反転］ → すぐに範囲の中が反転し、範囲の外は変わらない。「元に戻す: ネガポジ反転」",
            inside < 1.5 && outside == 0 && AppDriver.Norm(undo).StartsWith("元に戻す: ネガポジ反転"),
            $"反転との差 {inside:F2} ／ 外の差 {outside:F3} ／ {undo}");

        // Ctrl+I でもう一度かけると元の見た目に戻り、元に戻すで 1 段ずつ戻る
        app.Shortcut(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_I);
        var twice = app.SettleAndCapture(1200);
        string undoTwice = app.UndoHeader();
        app.Driver.Menu("編集", "元に戻す");
        var undone = app.SettleAndCapture(1200);
        double twiceDiff = Pixels.PixelDiff(twice, before), undoneDiff = Pixels.PixelDiff(undone, inverted);
        Check.That("T11 Ctrl+I → もう一度反転して元の見た目に戻る（「元に戻す: ネガポジ反転」）。［元に戻す］ → 1 回反転した見た目に戻る",
            twiceDiff < 0.3 && AppDriver.Norm(undoTwice).StartsWith("元に戻す: ネガポジ反転") && undoneDiff < 0.3,
            $"元との差 {twiceDiff:F2} ／ {undoTwice} ／ 元に戻した後の、1 回目との差 {undoneDiff:F2}");

        // 選択範囲が無いときは画像全体。編集パネルでぼかしのプレビュー中でも、プレビューをやめて反転だけをかける
        app.Shortcut(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_D);
        Waits.Until(() => app.SelectionInStatus() is null, TimeSpan.FromSeconds(3));
        var plain = app.SettleAndCapture();
        app.Driver.Menu("フィルター", "ぼかし");
        Thread.Sleep(400);
        var radius = app.FilterParameter("半径");
        WebDezaApp.SetSlider(radius, 10);
        var blurred = app.SettleAndCapture(1000);
        app.Shortcut(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_I);
        Waits.Until(() => WebDezaApp.SliderValue(radius) == 0, TimeSpan.FromSeconds(10));
        var whole = app.SettleAndCapture(1000);
        SaveShot(whole, "T11_invert_whole");
        var area = Rectangle.Inflate(bounds, -3, -3);
        double blurDiff = Pixels.PixelDiff(blurred, plain), wholeDiff = Pixels.InvertedDiff(whole, plain, area);
        Check.That("T11 選択範囲なしで、ぼかしのプレビュー中に Ctrl+I → プレビューが消えて半径が 0 に戻り、画像全体が反転する（ぼかしはかからない）",
            blurDiff > 0.3 && wholeDiff < 1.5 && WebDezaApp.SliderValue(radius) == 0,
            $"プレビューの差 {blurDiff:F2} ／ 全体の反転との差 {wholeDiff:F2} ／ 半径 {WebDezaApp.SliderValue(radius)}");
        Check.AssertAll();
    }

    // ---------------------------------------------------------------- 足したフィルターを一通りかける（実装計画書 15-6。段階 16・17 で足す）

    /// <summary>
    /// 一通りかけるフィルターと、動かす値。値が無く、UsesPanel でもなければ、パラメーターが無く、メニューで選ぶとすぐにかかる。
    /// UsesPanel は、値を動かさずに編集パネルの［適用］でかけるもの（既定値で画像が変わるフィルター。レンガ模様）
    /// </summary>
    private sealed record FilterCase(string Name, params (string Parameter, double Value)[] Values)
    {
        public bool UsesPanel { get; init; } = Values.Length > 0;
    }

    /// <summary>
    /// 段階 15 以降に足したフィルター（モザイクとネガポジ反転は、上のテストで確かめている）。
    /// 前のフィルターの結果に重ねてかけるので、中がはっきり変わる順に並べる（ノイズ除去は、ほとんど黒になるエッジ抽出より前に置く）
    /// </summary>
    private static readonly FilterCase[] AddedFilters =
    [
        new("明度・コントラスト調整", ("明度", 30)),
        new("ガンマ・レベル補正", ("ガンマ", 2)),
        new("色相・彩度調整", ("色相", 90)),
        new("セピア調"),
        new("グレイスケール"),
        new("シャープ", ("量", 300), ("半径", 5)),
        new("ノイズ除去", ("半径", 5)),
        new("エッジ抽出"),
        new("エンボス"),
        new("カラー合成", ("不透明度", 60)),
        new("ラスタ効果", ("振幅", 20)),
        new("CG原画調変換"),
        new("レンガ模様") { UsesPanel = true },
    ];

    [UiFact]
    [Trait("No", "T11")]
    public void T11_AddedFilters_ApplyEachToSelection()
    {
        var app = OpenInWebDeza(SamplePng);
        app.SetSelection(FilterRange.X, FilterRange.Y, FilterRange.Width, FilterRange.Height);
        var before = app.SettleAndCapture();
        var content = before.ContentBounds();
        if (!Check.That("T11 キャンバスに画像が見える", content is not null))
        {
            Check.AssertAll();
            return;
        }
        var range = Pixels.MapImageRect(content!.Value, 1200, 900, FilterRange);

        // 前のフィルターをかけた後の見た目と比べる（かけた結果は重なっていく）
        for (int i = 0; i < AddedFilters.Length; i++)
        {
            var filter = AddedFilters[i];
            string what;
            app.Driver.Menu("フィルター", filter.Name);
            if (filter.UsesPanel)
            {
                Thread.Sleep(400);
                var section = app.FilterSection();
                foreach (var (parameter, value) in filter.Values) WebDezaApp.SetSlider(app.FilterParameter(parameter), value);
                app.SettleAndCapture(1000);
                AppDriver.Invoke(AppDriver.ById(section, "FilterApplyButton") ?? throw new InvalidOperationException("［適用］が無い"));
                what = filter.Values.Length > 0
                    ? $"［{filter.Name}…］で{string.Join("・", filter.Values.Select(v => $"{v.Parameter}を {v.Value}"))} にして［適用］"
                    : $"［{filter.Name}…］を既定値のまま［適用］";
            }
            else
            {
                what = $"［{filter.Name}］（すぐにかかる）";
            }

            Waits.Until(() => AppDriver.Norm(app.UndoHeader()).StartsWith($"元に戻す: {filter.Name}"), TimeSpan.FromSeconds(10));
            var after = app.SettleAndCapture(1000);
            SaveShot(after, $"T11_added_{i + 1}");
            string undo = app.UndoHeader();
            double outside = Pixels.OutsideDiff(before, after, range, FrameMargin);
            double inside = Pixels.RegionDiff(before, after, range.Left, range.Top, range.Right, range.Bottom);
            Check.That($"T11 選択範囲に{what} → 範囲の中だけが変わる。「元に戻す: {filter.Name}」",
                outside == 0 && inside > 1 && AppDriver.Norm(undo).StartsWith($"元に戻す: {filter.Name}"),
                $"外の差 {outside:F3} ／ 中の差 {inside:F2} ／ {undo}");
            before = after;
        }
        Check.AssertAll();
    }

    [UiFact]
    [Trait("No", "T11")]
    public void T11_Brick_PreviewsWhenChosen_AndRestsAfterApply()
    {
        // 既定値で画像が変わるフィルター（設計書 F-06。実装計画書 17-5）: 選ぶとすぐにプレビューが出て、適用の後は休む
        var app = OpenInWebDeza(SamplePng);
        app.SetSelection(FilterRange.X, FilterRange.Y, FilterRange.Width, FilterRange.Height);
        var before = app.SettleAndCapture();
        var content = before.ContentBounds();
        if (!Check.That("T11 キャンバスに画像が見える", content is not null))
        {
            Check.AssertAll();
            return;
        }
        var range = Pixels.MapImageRect(content!.Value, 1200, 900, FilterRange);

        app.Driver.Menu("フィルター", "レンガ模様");
        var preview = app.SettleAndCapture(1200);
        SaveShot(preview, "T11_brick_preview");
        var section = app.FilterSection();
        var apply = AppDriver.ById(section, "FilterApplyButton") ?? throw new InvalidOperationException("［適用］が無い");
        double previewInside = Pixels.RegionDiff(before, preview, range.Left, range.Top, range.Right, range.Bottom);
        double previewOutside = Pixels.OutsideDiff(before, preview, range, FrameMargin);
        Check.That("T11 選択範囲を作り、［フィルター］→［レンガ模様…］ → 値を変えなくても、すぐに範囲の中にプレビューが出て、［適用］が有効。画像はまだ変わらない",
            previewInside > 1 && previewOutside == 0 && apply.IsEnabled && !app.IsDirty(),
            $"中の差 {previewInside:F2} ／ 外の差 {previewOutside:F3} ／ ［適用］ {apply.IsEnabled} ／ {app.ActiveDocumentTitle()}");

        AppDriver.Invoke(apply);
        Waits.Until(app.IsDirty, TimeSpan.FromSeconds(10));
        var applied = app.SettleAndCapture(1200);
        var later = app.SettleAndCapture(1500); // 休んでいれば、適用した画像にもう一度かけたプレビューは出ない
        SaveShot(later, "T11_brick_applied");
        string undo = app.UndoHeader();
        double toPreview = Pixels.PixelDiff(applied, preview), afterRest = Pixels.PixelDiff(later, applied);
        Check.That("T11 ［適用］ → プレビューと同じ見た目で確定し（「元に戻す: レンガ模様」）、その後はプレビューが出ず［適用］が無効（休む）",
            AppDriver.Norm(undo).StartsWith("元に戻す: レンガ模様") && toPreview < 0.5 && afterRest < 0.1 && !apply.IsEnabled,
            $"{undo} ／ プレビューとの差 {toPreview:F2} ／ 休んでいる間の変化 {afterRest:F2} ／ ［適用］ {apply.IsEnabled}");

        app.Driver.Menu("フィルター", "レンガ模様");
        var again = app.SettleAndCapture(1200);
        double againDiff = Pixels.PixelDiff(again, later);
        Check.That("T11 もう一度［フィルター］→［レンガ模様…］ → 休みが終わり、［適用］が有効になる（確定した画像にかけたプレビューが出る）",
            apply.IsEnabled, $"［適用］ {apply.IsEnabled} ／ 確定した見た目との差 {againDiff:F2}");
        Check.AssertAll();
    }

    /// <summary>
    /// モザイクの各ブロックの中（境目から 4 分の 1 ずつ離れた所）の色のばらつきの、いちばん大きいもの。
    /// 境目の近くは、縮小して描くときに隣のブロックと混ざるので見ない
    /// </summary>
    private static int MosaicBlockSpread(Pixels shot, Rectangle content)
    {
        int spread = 0;
        for (int by = 0; by < FilterRange.Height / MosaicBlock; by++)
            for (int bx = 0; bx < FilterRange.Width / MosaicBlock; bx++)
            {
                var block = new Rectangle(FilterRange.X + bx * MosaicBlock + MosaicBlock / 4, FilterRange.Y + by * MosaicBlock + MosaicBlock / 4,
                    MosaicBlock / 2, MosaicBlock / 2);
                spread = Math.Max(spread, shot.Spread(Pixels.MapImageRect(content, 1200, 900, block)));
            }
        return spread;
    }

    private static string Target(FlaUI.Core.AutomationElements.AutomationElement section) =>
        AppDriver.ById(section, "FilterTargetText")?.Name ?? "";

    private static bool SafeIsDirty(WebDezaApp app)
    {
        try { return app.IsDirty(); }
        catch (Exception ex) when (Waits.IsTransient(ex)) { return false; }
    }
}
