using System.IO;
using WebDeza.Core;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Wic;
using WebDeza.Services;
using WebDeza.ViewModels;
using WebDeza.Views.Canvas;

namespace WebDeza.Tests.ViewModels;

/// <summary>
/// メニューとツールバーのコマンド（設計書 4.2・4.3、V42。実装計画書 7-1 から）。
/// コマンドが出来るステップで、そのコマンドの有効・無効の確認をここに足していく。
/// </summary>
public sealed class MainViewModelCommandTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeFormat _fake = new("fake", ".fake");
    private readonly FormatRegistry _formats = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly MainViewModel _vm;

    public MainViewModelCommandTests()
    {
        _formats.AddWicFormats();
        _formats.Register(_fake);
        _vm = new MainViewModel(_formats, new SettingsService(_formats, _temp.Combine("settings.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")));
    }

    public void Dispose() => _temp.Dispose();

    private string CreateFile(string name)
    {
        var path = _temp.Combine(name);
        File.WriteAllBytes(path, new byte[16]);
        return path;
    }

    // ---------------------------------------------------------------- V42: 画像が無いとき

    [Fact]
    public void NoImage_OpenAndExitAreEnabled()
    {
        Assert.False(_vm.HasImage);
        Assert.True(_vm.OpenCommand.CanExecute(null));
        Assert.True(_vm.ExitCommand.CanExecute(null));
        Assert.False(_vm.CloseCommand.CanExecute(null));
        Assert.False(_vm.CloseAllCommand.CanExecute(null));
        Assert.False(_vm.CascadeWindowsCommand.CanExecute(null));
        Assert.False(_vm.TileWindowsCommand.CanExecute(null));
        Assert.False(_vm.ZoomInCommand.CanExecute(null));
        Assert.False(_vm.ZoomOutCommand.CanExecute(null));
        Assert.False(_vm.ZoomToFitCommand.CanExecute(null));
        Assert.False(_vm.ZoomToActualSizeCommand.CanExecute(null));
        Assert.False(_vm.SelectAllCommand.CanExecute(null));
        Assert.False(_vm.DeselectCommand.CanExecute(null));
        Assert.False(_vm.CropCommand.CanExecute(null));
        Assert.False(_vm.UndoCommand.CanExecute(null));
        Assert.False(_vm.RedoCommand.CanExecute(null));
        Assert.Equal("元に戻す(_U)", _vm.UndoHeader);
        Assert.Equal("やり直し(_R)", _vm.RedoHeader);
        Assert.False(_vm.RotateRightCommand.CanExecute(null));
        Assert.False(_vm.RotateLeftCommand.CanExecute(null));
        Assert.False(_vm.FlipHorizontalCommand.CanExecute(null));
        Assert.False(_vm.FlipVerticalCommand.CanExecute(null));
        Assert.False(_vm.ResizeImageCommand.CanExecute(null));
        Assert.False(_vm.SelectFilterCommand.CanExecute(new FakeFilter()));
    }

    // ---------------------------------------------------------------- メニュー［フィルター］（9-7）

    [Fact]
    public async Task SelectFilter_SwitchesPanel_AndExpandsIt()
    {
        var filters = new WebDeza.Imaging.Filters.FilterRegistry();
        var first = new FakeFilter("first");
        var second = new FakeFilter("second");
        filters.Register(first);
        filters.Register(second);
        var vm = new MainViewModel(_formats, new SettingsService(_formats, _temp.Combine("settings2.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")), filters: filters);
        Assert.False(vm.SelectFilterCommand.CanExecute(second)); // 画像が無いときは無効
        await vm.LoadAsync(CreateFile("a.fake"));
        vm.FilterPanel.IsExpanded = false;

        Assert.True(vm.SelectFilterCommand.CanExecute(second));
        Assert.False(vm.SelectFilterCommand.CanExecute(null));
        vm.SelectFilterCommand.Execute(second);

        Assert.Same(second, vm.FilterPanel.SelectedFilter);
        Assert.True(vm.FilterPanel.IsExpanded); // 閉じていたら開く
        Assert.False(vm.ActiveDocument!.CanUndo); // 選ぶだけで、かけない
    }

    [Fact]
    public async Task SelectFilter_Mosaic_SwitchesPanelToMosaic()
    {
        // 14-1: メニューで［モザイク…］を選ぶと、編集パネルの「フィルター」がモザイクになり、ブロックの大きさの入力欄ができる
        var formats = new FormatRegistry();
        var filters = new WebDeza.Imaging.Filters.FilterRegistry();
        WebDeza.Composition.AppModules.Register(formats, filters, new ToolRegistry());
        formats.Register(new FakeFormat("fake2", ".fake2"));
        var vm = new MainViewModel(formats, new SettingsService(formats, _temp.Combine("settings3.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")), filters: filters);
        await vm.LoadAsync(CreateFile("a.fake2"));
        var mosaic = filters.Find(WebDeza.Imaging.Filters.MosaicFilter.FilterId)!;

        Assert.True(vm.SelectFilterCommand.CanExecute(mosaic));
        vm.SelectFilterCommand.Execute(mosaic);

        Assert.Same(mosaic, vm.FilterPanel.SelectedFilter);
        var size = Assert.IsType<NumericParameterViewModel>(Assert.Single(vm.FilterPanel.Parameters));
        Assert.Equal(("ブロックの大きさ", true, 1.0, 200.0), (size.DisplayName, size.IsInteger, size.Minimum, size.Maximum));
        Assert.False(vm.FilterPanel.ApplyCommand.CanExecute(null)); // 既定値（1）では［適用］できない
        Assert.Equal("モザイク…", WebDeza.Views.MainWindow.FilterMenuHeader(mosaic.DisplayName));
    }

    [Fact]
    public async Task SelectFilter_Brick_PreviewsAtOnce_AndSelectingAgainEndsRest()
    {
        // 17-4（V48）: メニューで［レンガ模様…］を選ぶと、すぐに既定値でプレビューが出る。適用して休んだ後も、選び直すと出る
        var formats = new FormatRegistry();
        var filters = new WebDeza.Imaging.Filters.FilterRegistry();
        WebDeza.Composition.AppModules.Register(formats, filters, new ToolRegistry());
        formats.Register(new FakeFormat("fake2", ".fake2"));
        var vm = new MainViewModel(formats, new SettingsService(formats, _temp.Combine("settings4.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")), filters: filters);
        await vm.LoadAsync(CreateFile("a.fake2"));
        var brick = filters.Find(WebDeza.Imaging.Filters.BrickFilter.FilterId)!;
        var panel = vm.FilterPanel;

        vm.SelectFilterCommand.Execute(brick);
        await panel.PreviewTask;
        Assert.Same(brick, panel.SelectedFilter);
        Assert.True(vm.ActiveDocument!.IsPreviewing);
        Assert.True(panel.ApplyCommand.CanExecute(null));
        Assert.Equal("レンガ模様…", WebDeza.Views.MainWindow.FilterMenuHeader(brick.DisplayName));

        await panel.ApplyCommand.ExecuteAsync(null);
        await panel.PreviewTask;
        Assert.True(panel.IsResting);
        Assert.False(vm.ActiveDocument.IsPreviewing);

        vm.SelectFilterCommand.Execute(brick);
        await panel.PreviewTask;
        Assert.False(panel.IsResting);
        Assert.True(vm.ActiveDocument.IsPreviewing);
    }

    [Theory]
    [InlineData("ぼかし", true, "ぼかし…")]
    [InlineData("a_b", true, "a__b…")] // 「_」はアクセスキーの印にしない
    [InlineData("ネガポジ反転", false, "ネガポジ反転")] // パラメーターの無いフィルターは「…」を付けない
    [InlineData("a_b", false, "a__b")]
    public void FilterMenuHeader_AddsEllipsisOnlyWithParameters(string name, bool hasParameters, string expected)
        => Assert.Equal(expected, WebDeza.Views.MainWindow.FilterMenuHeader(name, hasParameters));

    // ---------------------------------------------------------------- 画像サイズの変更（9-4）

    [Fact]
    public async Task ResizeImage_Ok_ResizesAndPushesOneStep()
    {
        await _vm.LoadAsync(CreateFile("a.fake")); // 30×20
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(1, 1, 10, 10);
        _dialogs.OnImageSizeDialog = dialog =>
        {
            dialog.WidthText = "15"; // 縦横比を保つので、高さは 10
            return true;
        };

        Assert.True(_vm.ResizeImageCommand.CanExecute(null)); // 選択範囲が無くても使える（画像全体が対象）
        await _vm.ResizeImageCommand.ExecuteAsync(null);

        var shown = Assert.Single(_dialogs.ImageSizeDialogs);
        Assert.Equal((30, 20), (shown.CurrentWidth, shown.CurrentHeight)); // 今の大きさを出す
        Assert.Equal((15, 10), (document.ImageWidth, document.ImageHeight));
        Assert.Equal((15, 10), (document.Display.ImageWidth, document.Display.ImageHeight));
        Assert.Equal(1, document.History.UndoCount); // 履歴に 1 段積む
        Assert.Equal(MainViewModel.ResizeEditName, document.UndoName);
        Assert.Equal("元に戻す: 画像サイズの変更(_U)", _vm.UndoHeader);
        Assert.Null(document.Selection); // 選択範囲は解除する
        Assert.Equal(1, document.ResetViewRequest); // 全体表示に戻す
        Assert.True(document.HasUnexportedEdits);

        await _vm.UndoCommand.ExecuteAsync(null);
        Assert.Equal((30, 20), (document.ImageWidth, document.ImageHeight));
    }

    [Fact]
    public async Task ResizeImage_Cancel_DoesNothing()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(1, 1, 10, 10);
        _dialogs.OnImageSizeDialog = dialog =>
        {
            dialog.WidthText = "15";
            return false;
        };

        await _vm.ResizeImageCommand.ExecuteAsync(null);

        Assert.Equal((30, 20), (document.ImageWidth, document.ImageHeight));
        Assert.False(document.CanUndo);
        Assert.Equal(new WebDeza.Imaging.PixelRect(1, 1, 10, 10), document.Selection);
    }

    [Fact]
    public async Task ResizeImage_SameSize_DoesNotPushHistory()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        _dialogs.OnImageSizeDialog = _ => true; // そのまま OK

        await _vm.ResizeImageCommand.ExecuteAsync(null);

        Assert.False(document.CanUndo);
        Assert.False(document.HasUnexportedEdits);
        Assert.Equal(0, document.ResetViewRequest);
    }

    [Fact]
    public async Task ResizeImage_WithoutKeepAspect_UsesBothSides()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        _dialogs.OnImageSizeDialog = dialog =>
        {
            dialog.KeepAspect = false;
            dialog.WidthText = "60";
            dialog.HeightText = "7";
            return true;
        };

        await _vm.ResizeImageCommand.ExecuteAsync(null);

        Assert.Equal((60, 7), (document.ImageWidth, document.ImageHeight));
    }

    // ---------------------------------------------------------------- 回転・反転（V34。9-3）

    /// <summary>(x, y) の画素の 4 バイト</summary>
    private static byte[] PixelAt(WebDeza.Imaging.ImageBuffer image, int x, int y)
        => image.Pixels.AsSpan((y * image.Width + x) * 4, 4).ToArray();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rotate_SwapsSize_ClearsSelection_AndResetsView(bool right)
    {
        var source = Pattern(30, 20);
        _fake.Image = source;
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(5, 2, 10, 8);
        Assert.True((right ? _vm.RotateRightCommand : _vm.RotateLeftCommand).CanExecute(null));

        await (right ? _vm.RotateRightCommand : _vm.RotateLeftCommand).ExecuteAsync(null);

        var image = document.Image;
        Assert.Equal((20, 30), (image.Width, image.Height)); // 幅と高さが入れ替わる
        // 右に 90°（時計回り）なら元の左上が右上に、左に 90° なら左下に来る
        Assert.Equal(PixelAt(source, 0, 0), right ? PixelAt(image, 19, 0) : PixelAt(image, 0, 29));
        Assert.Equal(PixelAt(source, 29, 0), right ? PixelAt(image, 19, 29) : PixelAt(image, 0, 0));
        Assert.Null(document.Selection); // 選択範囲は無くなる
        Assert.Equal(1, document.ResetViewRequest); // 全体表示に戻す
        Assert.Equal((20, 30), (document.Display.ImageWidth, document.Display.ImageHeight));
        Assert.Equal(right ? MainViewModel.RotateRightEditName : MainViewModel.RotateLeftEditName, document.UndoName);
        Assert.Equal(right ? "元に戻す: 右に 90° 回転(_U)" : "元に戻す: 左に 90° 回転(_U)", _vm.UndoHeader);
        Assert.True(document.HasUnexportedEdits);

        await _vm.UndoCommand.ExecuteAsync(null);
        Assert.Same(source, document.Image);
        Assert.Equal(2, document.ResetViewRequest);
    }

    [Fact]
    public async Task FlipHorizontal_MirrorsImageAndSelection()
    {
        var source = Pattern(30, 20);
        _fake.Image = source;
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(5, 2, 10, 8);

        await _vm.FlipHorizontalCommand.ExecuteAsync(null);

        var image = document.Image;
        Assert.Equal((30, 20), (image.Width, image.Height));
        for (int x = 0; x < 30; x++) Assert.Equal(PixelAt(source, x, 3), PixelAt(image, 29 - x, 3));
        Assert.Equal(new WebDeza.Imaging.PixelRect(15, 2, 10, 8), document.Selection); // X が W − X − 幅 になる
        Assert.Equal(0, document.ResetViewRequest); // 大きさが変わらないので、表示はそのまま
        Assert.Equal(MainViewModel.FlipHorizontalEditName, document.UndoName);
    }

    [Fact]
    public async Task FlipVertical_MirrorsImageAndSelection()
    {
        var source = Pattern(30, 20);
        _fake.Image = source;
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(5, 2, 10, 8);

        await _vm.FlipVerticalCommand.ExecuteAsync(null);

        var image = document.Image;
        for (int y = 0; y < 20; y++) Assert.Equal(PixelAt(source, 4, y), PixelAt(image, 4, 19 - y));
        Assert.Equal(new WebDeza.Imaging.PixelRect(5, 10, 10, 8), document.Selection); // Y が H − Y − 高さ になる
        Assert.Equal(0, document.ResetViewRequest);
        Assert.Equal(MainViewModel.FlipVerticalEditName, document.UndoName);
    }

    [Fact]
    public async Task Flip_WithoutSelection_StaysWithoutSelection()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;

        Assert.True(_vm.FlipHorizontalCommand.CanExecute(null)); // 回転・反転は選択範囲が無くてもできる（画像全体が対象）
        await _vm.FlipHorizontalCommand.ExecuteAsync(null);

        Assert.Null(document.Selection);
        Assert.Equal(1, document.History.UndoCount);
    }

    [Theory]
    [InlineData(true, 0, 0, 10, 5, 20, 0)]
    [InlineData(true, 20, 3, 10, 5, 0, 3)]
    [InlineData(false, 4, 0, 10, 5, 4, 15)]
    [InlineData(false, 4, 15, 10, 5, 4, 0)]
    public void MirrorSelection_MovesToOppositeSide(bool horizontal, int x, int y, int w, int h, int expectedX, int expectedY)
        => Assert.Equal(new WebDeza.Imaging.PixelRect(expectedX, expectedY, w, h),
            MainViewModel.MirrorSelection(new WebDeza.Imaging.PixelRect(x, y, w, h), 30, 20, horizontal));

    // ---------------------------------------------------------------- 元に戻す・やり直し（V29・V42。9-2）

    [Fact]
    public async Task UndoRedo_DisabledWithoutHistory()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));

        Assert.False(_vm.UndoCommand.CanExecute(null)); // V42: 履歴が無いときは無効
        Assert.False(_vm.RedoCommand.CanExecute(null));
        Assert.Equal("元に戻す (Ctrl+Z)", _vm.UndoToolTip);
        Assert.Equal("やり直し (Ctrl+Y)", _vm.RedoToolTip);
    }

    [Fact]
    public async Task UndoRedo_AfterCrop_ShowsOperationName()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(1, 2, 10, 8);
        var undoChanged = 0;
        var properties = new List<string?>();
        _vm.UndoCommand.CanExecuteChanged += (_, _) => undoChanged++;
        _vm.PropertyChanged += (_, e) => properties.Add(e.PropertyName);

        await _vm.CropCommand.ExecuteAsync(null);

        Assert.True(_vm.UndoCommand.CanExecute(null));
        Assert.False(_vm.RedoCommand.CanExecute(null));
        Assert.True(undoChanged > 0);
        Assert.Contains(nameof(MainViewModel.UndoHeader), properties);
        Assert.Equal("元に戻す: 切り抜き(_U)", _vm.UndoHeader);
        Assert.Equal("元に戻す: 切り抜き (Ctrl+Z)", _vm.UndoToolTip);
        Assert.Equal("やり直し(_R)", _vm.RedoHeader);

        await _vm.UndoCommand.ExecuteAsync(null);

        Assert.Equal((30, 20), (document.ImageWidth, document.ImageHeight));
        Assert.False(document.HasUnexportedEdits);
        Assert.False(_vm.UndoCommand.CanExecute(null));
        Assert.True(_vm.RedoCommand.CanExecute(null));
        Assert.Equal("元に戻す(_U)", _vm.UndoHeader);
        Assert.Equal("やり直し: 切り抜き(_R)", _vm.RedoHeader);
        Assert.Equal("やり直し: 切り抜き (Ctrl+Y)", _vm.RedoToolTip);
        Assert.Equal("画像: 30×20", _vm.StatusText);

        await _vm.RedoCommand.ExecuteAsync(null);

        Assert.Equal((10, 8), (document.ImageWidth, document.ImageHeight));
        Assert.True(document.HasUnexportedEdits);
        Assert.Equal("元に戻す: 切り抜き(_U)", _vm.UndoHeader);
        Assert.Equal("やり直し(_R)", _vm.RedoHeader);
    }

    [Fact]
    public async Task Undo_UsesHistoryOfActiveDocument()
    {
        // V29: 画像 A を編集 → B をアクティブに → A に戻って元に戻す → A の編集が 1 段戻る（B は変わらない）
        await _vm.OpenPathsAsync([CreateFile("a.fake"), CreateFile("b.fake")]);
        var a = _vm.Documents[0];
        var b = _vm.Documents[1];
        _vm.ActiveDocument = a;
        a.Selection = new WebDeza.Imaging.PixelRect(0, 0, 10, 10);
        await _vm.CropCommand.ExecuteAsync(null);
        b.Selection = new WebDeza.Imaging.PixelRect(0, 0, 20, 10);
        _vm.ActiveDocument = b;
        await _vm.CropCommand.ExecuteAsync(null);
        await _vm.UndoCommand.ExecuteAsync(null); // B の履歴を戻す（A は変わらない）
        Assert.Equal((30, 20), (b.ImageWidth, b.ImageHeight));
        Assert.Equal((10, 10), (a.ImageWidth, a.ImageHeight));

        Assert.False(_vm.UndoCommand.CanExecute(null)); // B にはもう戻す編集が無い
        Assert.Equal("元に戻す(_U)", _vm.UndoHeader);

        _vm.ActiveDocument = a;
        Assert.True(_vm.UndoCommand.CanExecute(null));
        Assert.Equal("元に戻す: 切り抜き(_U)", _vm.UndoHeader);
        await _vm.UndoCommand.ExecuteAsync(null);

        Assert.Equal((30, 20), (a.ImageWidth, a.ImageHeight));
        Assert.False(a.CanUndo);
        Assert.True(b.CanRedo); // B の履歴はそのまま
        Assert.Equal((30, 20), (b.ImageWidth, b.ImageHeight));
    }

    [Fact]
    public async Task UndoRedo_DisabledWhileBusy()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(0, 0, 10, 10);
        await _vm.CropCommand.ExecuteAsync(null);
        await _vm.UndoCommand.ExecuteAsync(null);
        var gate = new ManualResetEventSlim();

        var editing = document.ApplyEditAsync("編集", (image, _) => { gate.Wait(TimeSpan.FromSeconds(10)); return image; },
            changedRegion: null, newSelection: null, resetView: false);
        Assert.False(_vm.UndoCommand.CanExecute(null));
        Assert.False(_vm.RedoCommand.CanExecute(null));
        gate.Set();
        await editing;

        Assert.True(_vm.UndoCommand.CanExecute(null));
        Assert.Equal("元に戻す: 編集(_U)", _vm.UndoHeader);
        Assert.False(_vm.RedoCommand.CanExecute(null)); // 新しく積んだので、やり直す先は消える
    }

    [Theory]
    [InlineData("元に戻す(_U)", "元に戻す: {0}(_U)", null, "元に戻す(_U)")]
    [InlineData("元に戻す(_U)", "元に戻す: {0}(_U)", "ぼかし", "元に戻す: ぼかし(_U)")]
    [InlineData("やり直し(_R)", "やり直し: {0}(_R)", "a_b", "やり直し: a__b(_R)")] // 「_」はアクセスキーの印にしない
    [InlineData("_Undo", "_Undo: {0}", "Crop", "_Undo: Crop")]                   // 英語（設計書 F-16）
    public void HistoryHeader_Format(string header, string namedFormat, string? name, string expected)
        => Assert.Equal(expected, MainViewModel.HistoryHeader(name, header, namedFormat));

    // ---------------------------------------------------------------- 切り抜き（V33。9-1）

    /// <summary>画素ごとに違う値を持つ画像（切り抜いた位置を確かめられる）</summary>
    private static WebDeza.Imaging.ImageBuffer Pattern(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i * 7 % 251);
        return WebDeza.Imaging.ImageBuffer.Create(width, height, pixels);
    }

    [Fact]
    public async Task Crop_CutsOutSelection_ClearsSelection_AndResetsView()
    {
        var source = Pattern(600, 400);
        _fake.Image = source;
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(10, 20, 300, 200);

        Assert.True(_vm.CropCommand.CanExecute(null));
        await _vm.CropCommand.ExecuteAsync(null);

        var image = document.Image;
        Assert.Equal((300, 200), (image.Width, image.Height));
        for (int y = 0; y < 200; y++)
        {
            Assert.True(source.Pixels.AsSpan(((20 + y) * 600 + 10) * 4, 300 * 4)
                .SequenceEqual(image.Pixels.AsSpan(y * 300 * 4, 300 * 4)), $"y = {y}");
        }
        Assert.Null(document.Selection);
        Assert.Equal(1, document.ResetViewRequest);
        Assert.Equal((300, 200), (document.Display.ImageWidth, document.Display.ImageHeight));
        Assert.Equal(MainViewModel.CropEditName, document.History.UndoName);
        Assert.True(document.HasUnexportedEdits);
        Assert.Equal("a.fake *", document.Title);
        Assert.Equal("画像: 300×200", _vm.StatusText); // 前の操作の知らせ（M09）は消す
        Assert.False(_vm.CropCommand.CanExecute(null)); // 選択範囲が無くなったので無効
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Crop_EnabledOnlyWithSelection()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        var changed = 0;
        _vm.CropCommand.CanExecuteChanged += (_, _) => changed++;

        Assert.False(_vm.CropCommand.CanExecute(null)); // V33・V42: 選択範囲が無いときは無効
        document.Selection = new WebDeza.Imaging.PixelRect(1, 1, 5, 5);
        Assert.True(_vm.CropCommand.CanExecute(null));
        Assert.True(changed > 0); // メニューに知らせる

        document.Selection = null;
        Assert.False(_vm.CropCommand.CanExecute(null));
        await _vm.CropCommand.ExecuteAsync(null); // 無効のときに呼ばれても何もしない
        Assert.False(document.History.CanUndo);
    }

    [Fact]
    public async Task Crop_FollowsActiveDocument()
    {
        await _vm.OpenPathsAsync([CreateFile("a.fake"), CreateFile("b.fake")]);
        _vm.Documents[0].Selection = new WebDeza.Imaging.PixelRect(1, 1, 5, 5);

        _vm.ActiveDocument = _vm.Documents[1];
        Assert.False(_vm.CropCommand.CanExecute(null));
        _vm.ActiveDocument = _vm.Documents[0];
        Assert.True(_vm.CropCommand.CanExecute(null));

        await _vm.CropCommand.ExecuteAsync(null);
        Assert.Equal((5, 5), (_vm.Documents[0].ImageWidth, _vm.Documents[0].ImageHeight));
        Assert.Equal((30, 20), (_vm.Documents[1].ImageWidth, _vm.Documents[1].ImageHeight)); // ほかの画像は変わらない
        Assert.False(_vm.Documents[1].HasUnexportedEdits);
    }

    [Fact]
    public async Task Editing_MakesAppBusy_UntilDone()
    {
        // 編集の確定中は、メニュー・ツールバー・編集パネルを無効にし、待機カーソルにする（設計書 4.2）
        await _vm.OpenPathsAsync([CreateFile("a.fake"), CreateFile("b.fake")]);
        var document = _vm.ActiveDocument!;
        document.Selection = new WebDeza.Imaging.PixelRect(1, 1, 5, 5);
        var gate = new ManualResetEventSlim();

        var editing = document.ApplyEditAsync("編集", (image, _) => { gate.Wait(TimeSpan.FromSeconds(10)); return image; },
            changedRegion: null, newSelection: document.Selection, resetView: false);

        Assert.True(_vm.IsBusy);
        Assert.False(_vm.IsEditPanelEnabled);
        Assert.False(_vm.CropCommand.CanExecute(null));
        Assert.False(_vm.RotateRightCommand.CanExecute(null));
        Assert.False(_vm.RotateLeftCommand.CanExecute(null));
        Assert.False(_vm.FlipHorizontalCommand.CanExecute(null));
        Assert.False(_vm.FlipVerticalCommand.CanExecute(null));
        Assert.False(_vm.ResizeImageCommand.CanExecute(null));
        Assert.False(_vm.SelectFilterCommand.CanExecute(new FakeFilter()));
        Assert.False(_vm.OpenCommand.CanExecute(null));
        Assert.False(_vm.CloseCommand.CanExecute(null));
        Assert.False(_vm.CloseAllCommand.CanExecute(null));
        Assert.False(_vm.ExitCommand.CanExecute(null));

        // 確定中にほかの画像に切り替わっても、確定が終わるまでは確定中のまま
        _vm.ActiveDocument = _vm.Documents.First(d => d != document);
        Assert.True(_vm.IsBusy);

        gate.Set();
        await editing;

        Assert.False(_vm.IsBusy);
        Assert.True(_vm.OpenCommand.CanExecute(null));
        Assert.Equal(1, document.History.UndoCount);
    }

    [Fact]
    public async Task EditFailure_ShowsM28_AfterBusyEnds()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        bool busyWhenShown = true;
        _dialogs.OnShowError = _ => busyWhenShown = _vm.IsBusy;

        await document.ApplyEditAsync("編集", (_, _) => throw new InvalidOperationException("x"),
            changedRegion: null, newSelection: null, resetView: true);

        Assert.Equal([Messages.M28_EditFailed("x")], _dialogs.Errors);
        Assert.False(busyWhenShown); // 待機カーソルのままメッセージを出さない
        Assert.False(_vm.IsBusy);
    }

    [Fact]
    public async Task ClosedDocument_NoLongerMakesAppBusy()
    {
        await _vm.OpenPathsAsync([CreateFile("a.fake"), CreateFile("b.fake")]);
        var closed = _vm.Documents[0];
        _vm.CloseCommand.Execute(closed);
        var cleared = _vm.Documents[0];
        _vm.CloseAllCommand.Execute(null);

        // 閉じた画像を（参照が残っていて）編集しても、アプリは確定中にならない
        var busy = new List<bool>();
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.IsBusy)) busy.Add(_vm.IsBusy); };
        await closed.ApplyEditAsync("編集", (image, _) => image, null, null, false);
        await cleared.ApplyEditAsync("編集", (image, _) => image, null, null, false);

        Assert.Empty(busy);
    }

    // ---------------------------------------------------------------- 選択範囲（8-5）

    [Fact]
    public async Task SelectAll_SelectsWholeImage()
    {
        _fake.Image = WebDeza.Imaging.ImageBuffer.Create(120, 80, new byte[120 * 80 * 4]);
        await _vm.LoadAsync(CreateFile("a.fake"));

        Assert.True(_vm.SelectAllCommand.CanExecute(null));
        _vm.SelectAllCommand.Execute(null);

        Assert.Equal(new WebDeza.Imaging.PixelRect(0, 0, 120, 80), _vm.ActiveDocument!.Selection);
    }

    [Fact]
    public async Task SelectAll_WithAspect_LargestRectInCenter()
    {
        // 比率が決まっていれば、その比率でいちばん大きい矩形を中央に置く（CropFrameCalculator.Initial）
        _fake.Image = WebDeza.Imaging.ImageBuffer.Create(120, 80, new byte[120 * 80 * 4]);
        _vm.Settings.SelectionAspect = WebDeza.Models.SelectionAspectData.Fixed(1, 1);
        await _vm.LoadAsync(CreateFile("a.fake"));

        _vm.SelectAllCommand.Execute(null);

        Assert.Equal(new WebDeza.Imaging.PixelRect(20, 0, 80, 80), _vm.ActiveDocument!.Selection);
    }

    [Fact]
    public async Task Deselect_EnabledOnlyWithSelection()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        var changed = 0;
        _vm.DeselectCommand.CanExecuteChanged += (_, _) => changed++;

        Assert.False(_vm.DeselectCommand.CanExecute(null)); // V42: 選択範囲が無いときは無効
        document.Selection = new WebDeza.Imaging.PixelRect(1, 1, 5, 5);
        Assert.True(_vm.DeselectCommand.CanExecute(null));
        Assert.True(changed > 0); // メニューに知らせる

        _vm.DeselectCommand.Execute(null);

        Assert.Null(document.Selection);
        Assert.False(_vm.DeselectCommand.CanExecute(null));
    }

    [Fact]
    public async Task Deselect_FollowsActiveDocument()
    {
        await _vm.OpenPathsAsync([CreateFile("a.fake"), CreateFile("b.fake")]);
        _vm.Documents[0].Selection = new WebDeza.Imaging.PixelRect(1, 1, 5, 5);

        _vm.ActiveDocument = _vm.Documents[1];
        Assert.False(_vm.DeselectCommand.CanExecute(null));
        _vm.ActiveDocument = _vm.Documents[0];
        Assert.True(_vm.DeselectCommand.CanExecute(null));
    }

    // ---------------------------------------------------------------- 編集パネル（8-7）

    [Fact]
    public async Task EditPanel_FollowsActiveDocument_AndDisabledWithoutImageOrWhileBusy()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(_vm.IsEditPanelEnabled); // 画像が無い（設計書 4.2）
        Assert.Null(_vm.SelectionPanel.Document);

        await _vm.OpenPathsAsync([CreateFile("a.fake"), CreateFile("b.fake")]);
        Assert.True(_vm.IsEditPanelEnabled);
        Assert.Contains(nameof(MainViewModel.IsEditPanelEnabled), changed);
        Assert.Same(_vm.ActiveDocument, _vm.SelectionPanel.Document);

        _vm.Documents[0].Selection = new WebDeza.Imaging.PixelRect(1, 2, 3, 4);
        _vm.ActiveDocument = _vm.Documents[0];
        Assert.Equal("3", _vm.SelectionPanel.WidthText);

        _vm.IsBusy = true; // 読み込み中・編集の確定中
        Assert.False(_vm.IsEditPanelEnabled);
        _vm.IsBusy = false;

        _vm.CloseAllCommand.Execute(null);
        Assert.False(_vm.IsEditPanelEnabled);
        Assert.Null(_vm.SelectionPanel.Document);
    }

    [Fact]
    public async Task UseSelectTool_SwitchesToSelect()
    {
        var vm = CreateWithTools(out var tools);
        await vm.LoadAsync(CreateFile("a.fake"));
        vm.SelectToolByShortcut(System.Windows.Input.Key.H);

        Assert.True(vm.UseSelectToolCommand.CanExecute(null));
        vm.UseSelectToolCommand.Execute(null);

        Assert.Equal(SelectToolFactory.ToolId, vm.CurrentTool!.Id);
    }

    [Fact]
    public void UseSelectTool_NoImage_Disabled()
    {
        var vm = CreateWithTools(out _);

        Assert.False(vm.UseSelectToolCommand.CanExecute(null));
    }

    // ---------------------------------------------------------------- 道具（8-4）

    private MainViewModel CreateWithTools(out ToolRegistry tools)
    {
        tools = new ToolRegistry();
        tools.Register(new SelectToolFactory());
        tools.Register(new HandToolFactory());
        return new MainViewModel(_formats, new SettingsService(_formats, _temp.Combine("settings2.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app2.log")), tools);
    }

    [Fact]
    public void Tools_ButtonsFollowRegistrationAndFirstIsDefault()
    {
        var vm = CreateWithTools(out var tools);

        Assert.Equal(new[] { "M", "H" }, vm.ToolItems.Select(t => t.ShortcutText));
        Assert.Equal(new[] { "選択 (M)", "手のひら (H)" }, vm.ToolItems.Select(t => t.ToolTip));
        // 標準の道具は、ボタンにアイコンを出す（実装計画書 19-1）
        Assert.Equal(new[] { "", "" }, vm.ToolItems.Select(t => t.ButtonContent));
        Assert.All(vm.ToolItems, t => Assert.True(t.HasIcon));
        Assert.Same(tools.All[0], vm.CurrentTool);
        Assert.Equal(new[] { true, false }, vm.ToolItems.Select(t => t.IsSelected));
    }

    [Fact]
    public void Tools_NoImage_CannotSwitch()
    {
        var vm = CreateWithTools(out var tools);

        Assert.False(vm.SelectToolCommand.CanExecute(vm.ToolItems[1]));
        Assert.False(vm.SelectToolByShortcut(System.Windows.Input.Key.H));
        Assert.Same(tools.All[0], vm.CurrentTool);
    }

    [Fact]
    public async Task Tools_WithImage_SwitchByButtonAndKey()
    {
        var vm = CreateWithTools(out var tools);
        await vm.LoadAsync(CreateFile("a.fake"));

        Assert.True(vm.SelectToolCommand.CanExecute(vm.ToolItems[1]));
        vm.SelectToolCommand.Execute(vm.ToolItems[1]);
        Assert.Same(tools.All[1], vm.CurrentTool);
        Assert.Equal(new[] { false, true }, vm.ToolItems.Select(t => t.IsSelected));

        Assert.True(vm.SelectToolByShortcut(System.Windows.Input.Key.M));
        Assert.Same(tools.All[0], vm.CurrentTool);
        Assert.False(vm.SelectToolByShortcut(System.Windows.Input.Key.Q)); // 登録の無いキー
        Assert.Same(tools.All[0], vm.CurrentTool);
    }

    [Fact]
    public async Task Tools_WhileLoading_CannotSwitch()
    {
        var vm = CreateWithTools(out var tools);
        await vm.LoadAsync(CreateFile("a.fake"));
        var gate = new ManualResetEventSlim();
        _fake.OnDecode = () => gate.Wait(TimeSpan.FromSeconds(10));

        var loading = vm.LoadAsync(CreateFile("b.fake"));
        Assert.False(vm.SelectToolByShortcut(System.Windows.Input.Key.H));
        Assert.False(vm.SelectToolCommand.CanExecute(vm.ToolItems[1]));
        gate.Set();
        await loading;

        Assert.True(vm.SelectToolByShortcut(System.Windows.Input.Key.H));
        Assert.Same(tools.All[1], vm.CurrentTool);
    }

    [Fact]
    public void Tools_NoneRegistered_NoCurrentTool()
    {
        Assert.Empty(_vm.ToolItems);
        Assert.Null(_vm.CurrentTool);
    }

    // ---------------------------------------------------------------- ズーム（8-2）

    [Fact]
    public async Task Zoom_WithImage_RequestsActionForActiveCanvas()
    {
        var requests = new List<ZoomRequest>();
        _vm.ZoomRequested += (_, request) => requests.Add(request);
        await _vm.LoadAsync(CreateFile("a.fake"));

        Assert.True(_vm.ZoomInCommand.CanExecute(null));
        _vm.ZoomInCommand.Execute(null);
        _vm.ZoomOutCommand.Execute(null);
        _vm.ZoomToFitCommand.Execute(null);
        _vm.ZoomToActualSizeCommand.Execute(null);

        Assert.Equal(new ZoomRequest[] { new(ZoomAction.In), new(ZoomAction.Out), new(ZoomAction.Fit), new(ZoomAction.ActualSize) }, requests);
    }

    // ---------------------------------------------------------------- 倍率の指定（23-1。V56）

    [Fact]
    public async Task ZoomToPercent_WithImage_RequestsPercentForActiveCanvas()
    {
        var requests = new List<ZoomRequest>();
        _vm.ZoomRequested += (_, request) => requests.Add(request);
        await _vm.LoadAsync(CreateFile("a.fake"));

        Assert.True(_vm.ZoomToPercentCommand.CanExecute(150.0));
        _vm.ZoomToPercentCommand.Execute(150.0);
        _vm.ZoomToPercentCommand.Execute(6.5);

        Assert.Equal(new[] { ZoomRequest.ToPercent(150), ZoomRequest.ToPercent(6.5) }, requests);
        Assert.Equal(ZoomAction.ToPercent, requests[0].Action);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-10.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public async Task ZoomToPercent_NotPositiveOrNotFinite_CannotExecute(double percent)
    {
        await _vm.LoadAsync(CreateFile("a.fake"));

        Assert.False(_vm.ZoomToPercentCommand.CanExecute(percent));
        Assert.False(_vm.ZoomToPercentCommand.CanExecute(null));
    }

    [Fact]
    public async Task ZoomToPercent_DisabledWithoutImageAndWhileLoading()
    {
        Assert.False(_vm.ZoomToPercentCommand.CanExecute(100.0)); // 画像が無い

        await _vm.LoadAsync(CreateFile("a.fake"));
        var gate = new ManualResetEventSlim();
        _fake.OnDecode = () => gate.Wait(TimeSpan.FromSeconds(10));
        var changed = 0;
        _vm.ZoomToPercentCommand.CanExecuteChanged += (_, _) => changed++;

        var loading = _vm.LoadAsync(CreateFile("b.fake"));
        Assert.False(_vm.ZoomToPercentCommand.CanExecute(100.0));
        gate.Set();
        await loading;
        Assert.True(_vm.ZoomToPercentCommand.CanExecute(100.0));
        Assert.True(changed >= 2);

        _vm.CloseAllCommand.Execute(null);
        Assert.False(_vm.ZoomToPercentCommand.CanExecute(100.0));
    }

    [Fact]
    public async Task ZoomRange_IsWrittenByCanvasToDocument()
    {
        // キャンバスが書く値（ステータスバーの倍率の操作に使う）。開いたばかりは 0（不明）
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        Assert.Equal((0.0, 0.0), (document.MinZoomPercent, document.MaxZoomPercent));

        var changed = new List<string?>();
        document.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        document.MinZoomPercent = 6.25;
        document.MaxZoomPercent = 3200;

        Assert.Equal(new[] { nameof(DocumentViewModel.MinZoomPercent), nameof(DocumentViewModel.MaxZoomPercent) }, changed);
    }

    [Fact]
    public async Task Zoom_DisabledWhileLoadingAndAfterClosing()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var gate = new ManualResetEventSlim();
        _fake.OnDecode = () => gate.Wait(TimeSpan.FromSeconds(10));

        var loading = _vm.LoadAsync(CreateFile("b.fake"));
        Assert.False(_vm.ZoomInCommand.CanExecute(null));
        gate.Set();
        await loading;
        Assert.True(_vm.ZoomInCommand.CanExecute(null));

        _vm.CloseAllCommand.Execute(null);
        Assert.False(_vm.ZoomToFitCommand.CanExecute(null));
    }

    [Fact]
    public async Task StatusText_DoesNotShowZoomPercent()
    {
        // 23-2: 倍率はステータスバーの右の入力欄に出すので、文字には出さない。倍率が変わっただけでは文字を更新しない
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;
        var changed = 0;
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.StatusText)) changed++; };

        document.ZoomPercent = 37.4; // キャンバスが書く
        Assert.Equal(0, changed);
        document.Selection = new WebDeza.Imaging.PixelRect(1, 2, 3, 4);

        Assert.Equal("画像: 30×20 ／ 選択範囲: (1, 2) 3×4 ／ " + Messages.M09_Opened(1, 0), _vm.StatusText);
        Assert.True(changed >= 1);
    }

    // ---------------------------------------------------------------- ステータスバーの倍率の操作（23-2。V57）

    /// <summary>キャンバスが描いたときと同じく、倍率と範囲を書く</summary>
    private static void Render(DocumentViewModel document, double percent, double min = 10, double max = 1000)
    {
        document.MinZoomPercent = min;
        document.MaxZoomPercent = max;
        document.ZoomPercent = percent;
    }

    [Fact]
    public async Task ZoomText_ShowsPercentOfActiveDocument()
    {
        Assert.Equal("", _vm.ZoomText); // 画像が無い
        await _vm.LoadAsync(CreateFile("a.fake"));
        Assert.Equal("", _vm.ZoomText); // まだ描いていない
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Render(_vm.ActiveDocument!, 37.4);

        Assert.Equal("37%", _vm.ZoomText);
        Assert.Contains(nameof(MainViewModel.ZoomText), changed);
        Assert.Contains(nameof(MainViewModel.ZoomSliderPosition), changed);
        Assert.Contains(nameof(MainViewModel.ZoomSliderTicks), changed);

        Render(_vm.ActiveDocument!, 6.25, min: 5);
        Assert.Equal("6.3%", _vm.ZoomText); // 10% 未満は小数 1 桁（今までのステータスバーと同じ形）
    }

    [Fact]
    public async Task ZoomText_FollowsActiveDocument()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var first = _vm.ActiveDocument!;
        Render(first, 50);
        await _vm.LoadAsync(CreateFile("b.fake"));
        var second = _vm.ActiveDocument!;
        Render(second, 200);
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.ActiveDocument = first;
        Assert.Equal("50%", _vm.ZoomText);
        Assert.Contains(nameof(MainViewModel.ZoomText), changed);
        Assert.Contains(nameof(MainViewModel.ZoomSliderPosition), changed);

        second.ZoomPercent = 400; // アクティブでない画像の倍率は、出しているものを変えない
        Assert.Equal("50%", _vm.ZoomText);
    }

    [Theory]
    [InlineData("150", 150.0)]
    [InlineData("150%", 150.0)]
    [InlineData("１５０％", 150.0)]
    [InlineData("5000", 1000.0)] // 範囲の外は収める
    [InlineData("1", 10.0)]
    public async Task ZoomText_Set_RequestsParsedPercent(string text, double expected)
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        Render(_vm.ActiveDocument!, 37);
        var requests = new List<ZoomRequest>();
        _vm.ZoomRequested += (_, request) => requests.Add(request);

        _vm.ZoomText = text;

        Assert.Equal(new[] { ZoomRequest.ToPercent(expected) }, requests);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1e3")]
    public async Task ZoomText_SetNotNumber_DoesNotZoomAndShowsCurrentAgain(string text)
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        Render(_vm.ActiveDocument!, 37);
        var requests = new List<ZoomRequest>();
        _vm.ZoomRequested += (_, request) => requests.Add(request);
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.ZoomText = text;

        Assert.Empty(requests);
        Assert.Contains(nameof(MainViewModel.ZoomText), changed); // 入力欄を今の倍率に戻す
        Assert.Equal("37%", _vm.ZoomText);
    }

    [Fact]
    public async Task ZoomText_SetBeforeRangeIsKnown_DoesNothing()
    {
        await _vm.LoadAsync(CreateFile("a.fake")); // まだ描いていない（範囲が 0）
        var requests = new List<ZoomRequest>();
        _vm.ZoomRequested += (_, request) => requests.Add(request);

        _vm.ZoomText = "150";

        Assert.Empty(requests);
    }

    [Fact]
    public async Task ZoomSliderPosition_IsLogarithmicAndRequestsPercent()
    {
        Assert.Equal(0, _vm.ZoomSliderPosition); // 画像が無い
        await _vm.LoadAsync(CreateFile("a.fake"));
        Render(_vm.ActiveDocument!, 100); // 10%〜1000% の真ん中
        var requests = new List<ZoomRequest>();
        _vm.ZoomRequested += (_, request) => requests.Add(request);

        Assert.Equal(0.5, _vm.ZoomSliderPosition, 12);
        _vm.ZoomSliderPosition = 1;
        _vm.ZoomSliderPosition = 0;
        _vm.ZoomSliderPosition = 0.75;

        Assert.Equal(3, requests.Count);
        Assert.Equal(1000, requests[0].Percent, 9);
        Assert.Equal(10, requests[1].Percent, 9);
        Assert.Equal(Math.Sqrt(10) * 100, requests[2].Percent, 9);
        Assert.All(requests, r => Assert.Equal(ZoomAction.ToPercent, r.Action));
    }

    [Fact]
    public async Task ZoomSliderTicks_IsAt100Percent()
    {
        Assert.Empty(_vm.ZoomSliderTicks); // 画像が無い
        await _vm.LoadAsync(CreateFile("a.fake"));
        Assert.Empty(_vm.ZoomSliderTicks); // まだ描いていない

        Render(_vm.ActiveDocument!, 37);

        Assert.Equal(0.5, Assert.Single(_vm.ZoomSliderTicks), 12);
    }

    [Fact]
    public async Task ZoomControls_DisabledWithoutImageAndWhileLoading()
    {
        Assert.False(_vm.IsZoomEnabled);
        Assert.False(_vm.ShowZoomInputCommand.CanExecute(null));
        await _vm.LoadAsync(CreateFile("a.fake"));
        Render(_vm.ActiveDocument!, 37);
        Assert.True(_vm.IsZoomEnabled);
        Assert.True(_vm.ShowZoomInputCommand.CanExecute(null));

        var gate = new ManualResetEventSlim();
        _fake.OnDecode = () => gate.Wait(TimeSpan.FromSeconds(10));
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var requests = new List<ZoomRequest>();
        _vm.ZoomRequested += (_, request) => requests.Add(request);

        var loading = _vm.LoadAsync(CreateFile("b.fake"));
        Assert.False(_vm.IsZoomEnabled);
        Assert.False(_vm.ShowZoomInputCommand.CanExecute(null));
        Assert.Contains(nameof(MainViewModel.IsZoomEnabled), changed);
        _vm.ZoomText = "150";          // 読み込み中は何もしない
        _vm.ZoomSliderPosition = 1;
        Assert.Empty(requests);
        gate.Set();
        await loading;
        Assert.True(_vm.IsZoomEnabled);

        _vm.CloseAllCommand.Execute(null);
        Assert.False(_vm.IsZoomEnabled);
        Assert.Equal("", _vm.ZoomText);
    }

    [Fact]
    public async Task ShowZoomInput_RequestsFocusOnZoomInput()
    {
        var requested = 0;
        _vm.ZoomInputFocusRequested += (_, _) => requested++;
        await _vm.LoadAsync(CreateFile("a.fake"));

        _vm.ShowZoomInputCommand.Execute(null);

        Assert.Equal(1, requested);
    }

    [Theory]
    [InlineData(37.4, "37%")]
    [InlineData(156.25, "156%")]
    [InlineData(100, "100%")]
    [InlineData(10, "10%")]
    [InlineData(6.25, "6.3%")]
    [InlineData(3.0, "3%")]
    [InlineData(3200, "3200%")]
    public void FormatZoomPercent_IntegerFrom10Percent(double percent, string expected)
    {
        Assert.Equal(expected, MainViewModel.FormatZoomPercent(percent));
    }

    // ---------------------------------------------------------------- 閉じる（7-2）

    [Fact]
    public async Task Close_ActiveDocument_DocumentsBecomeEmpty()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        Assert.True(_vm.CloseCommand.CanExecute(null));
        var closeChanged = 0;
        _vm.CloseCommand.CanExecuteChanged += (_, _) => closeChanged++;

        _vm.CloseCommand.Execute(null); // メニュー / Ctrl+W は引数なしで、アクティブな画像を閉じる

        Assert.Empty(_vm.Documents);
        Assert.Null(_vm.ActiveDocument);
        Assert.False(_vm.HasImage);
        Assert.Equal("webDeza", _vm.WindowTitle);
        Assert.Equal("", _vm.StatusText);
        Assert.False(_vm.CloseCommand.CanExecute(null));
        Assert.True(closeChanged > 0);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Close_WithDocument_ClosesThatDocument()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var document = _vm.ActiveDocument!;

        Assert.True(_vm.CloseCommand.CanExecute(document));
        _vm.CloseCommand.Execute(document); // 子ウィンドウの［閉じる］は、その画像を渡す

        Assert.Empty(_vm.Documents);
        Assert.Null(_vm.ActiveDocument);
    }

    [Fact]
    public async Task Close_DoesNotDeleteFile()
    {
        var path = CreateFile("a.fake");
        await _vm.LoadAsync(path);

        _vm.CloseCommand.Execute(null);

        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Close_ReleasesDocument()
    {
        // 閉じた画像（画像・表示用画像・履歴）を、MainViewModel が持ち続けない（設計書 5.10-11）
        var weak = await LoadAndGetWeakReference();

        _vm.CloseCommand.Execute(null);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(weak.IsAlive);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private async Task<WeakReference> LoadAndGetWeakReference()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        return new WeakReference(_vm.ActiveDocument);
    }

    [Fact]
    public async Task WhileLoading_CloseIsDisabled()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));
        var gate = new ManualResetEventSlim();
        _fake.OnDecode = () => gate.Wait(TimeSpan.FromSeconds(10));

        var loading = _vm.LoadAsync(CreateFile("b.fake"));

        Assert.False(_vm.CloseCommand.CanExecute(null));
        _vm.CloseCommand.Execute(null); // 読み込み中に頼まれても閉じない
        Assert.Single(_vm.Documents);
        gate.Set();
        await loading;

        Assert.True(_vm.CloseCommand.CanExecute(null));
    }

    // ---------------------------------------------------------------- 終了

    [Fact]
    public void Exit_RaisesExitRequested()
    {
        var raised = 0;
        _vm.ExitRequested += (sender, _) =>
        {
            Assert.Same(_vm, sender);
            raised++;
        };

        _vm.ExitCommand.Execute(null);

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Exit_RemainsEnabledAfterOpeningImage()
    {
        await _vm.LoadAsync(CreateFile("a.fake"));

        Assert.True(_vm.HasImage);
        Assert.True(_vm.OpenCommand.CanExecute(null));
        Assert.True(_vm.ExitCommand.CanExecute(null));
    }

    // ---------------------------------------------------------------- 読み込み中（設計書 4.2: メニューを無効にする）

    [Fact]
    public async Task WhileLoading_OpenAndExitAreDisabled()
    {
        var gate = new ManualResetEventSlim();
        _fake.OnDecode = () => gate.Wait(TimeSpan.FromSeconds(10));
        var canExecuteChanged = 0;
        _vm.ExitCommand.CanExecuteChanged += (_, _) => canExecuteChanged++;

        var loading = _vm.LoadAsync(CreateFile("a.fake"));

        Assert.True(_vm.IsBusy);
        Assert.False(_vm.OpenCommand.CanExecute(null));
        Assert.False(_vm.ExitCommand.CanExecute(null));
        gate.Set();
        await loading;

        Assert.True(_vm.ExitCommand.CanExecute(null));
        Assert.Equal(2, canExecuteChanged); // 読み込みの始めと終わりに、メニューへ知らせる
    }

    // ---------------------------------------------------------------- アプリの情報（設計書 F-15。実装計画書 20-1）

    [Fact]
    public void ShowAbout_ShowsNameVersionAndCopyright()
    {
        // テストはパッケージなしで動くので exe 版。バージョンと著作権表記は WebDeza.csproj の <Version>・<Copyright>
        Assert.True(_vm.ShowAboutCommand.CanExecute(null));

        _vm.ShowAboutCommand.Execute(null);

        var (message, title) = Assert.Single(_dialogs.TitledMessages);
        Assert.Equal("webDeza について", title);
        Assert.Equal("webDeza\nバージョン 1.0.0（exe 版）\n\n© 2026 SystemAzmax", message);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public void OpenThirdPartyNotices_OpensFileBesideApp()
    {
        _vm.OpenThirdPartyNoticesCommand.Execute(null);

        Assert.Equal(new[] { AppInfoProvider.ThirdPartyNoticesPath }, _dialogs.OpenedWithDefaultApp);
        Assert.Empty(_dialogs.TitledMessages);
    }

    [Fact]
    public void OpenThirdPartyNotices_Failed_ShowsM30AndWritesLog()
    {
        // 開けなかったときは、タイトル「ライセンス情報」で、ファイルのパスと理由を出す（StoreReleaseKit の文）
        _dialogs.OpenWithDefaultAppFailure = new System.ComponentModel.Win32Exception("指定されたファイルが見つかりません。");

        _vm.OpenThirdPartyNoticesCommand.Execute(null);

        var (message, title) = Assert.Single(_dialogs.TitledMessages);
        Assert.Equal("ライセンス情報", title);
        Assert.Equal($"ライセンス情報のファイルを開けませんでした。\n\nファイル: {AppInfoProvider.ThirdPartyNoticesPath}\n詳細: 指定されたファイルが見つかりません。", message);
        Assert.Contains("Open third-party notices", File.ReadAllText(_temp.Combine("logs", "app.log")));
    }

    [Fact]
    public void OpenUserGuide_OpensGuideOfDisplayLanguage()
    {
        // 表示言語が日本語なら日本語版（AppAboutInfoTests で言語ごとに確かめている）。ガイドは公開リポジトリ SystemAzmax/webDeza に置く
        var original = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("ja-JP");
        try
        {
            _vm.OpenUserGuideCommand.Execute(null);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = original;
        }

        Assert.Equal(new[] { "https://github.com/SystemAzmax/webDeza/blob/main/docs/UserGuide_ja.md" }, _dialogs.OpenedWithDefaultApp);
        Assert.Empty(_dialogs.TitledMessages);
    }

    [Fact]
    public void OpenUserGuide_Failed_ShowsM31AndWritesLog()
    {
        _dialogs.OpenWithDefaultAppFailure = new System.ComponentModel.Win32Exception("既定のブラウザーがありません。");

        _vm.OpenUserGuideCommand.Execute(null);

        var (message, title) = Assert.Single(_dialogs.TitledMessages);
        Assert.Equal("使い方", title);
        Assert.Equal($"使い方ガイドを開けませんでした。\n\nURL: {AppInfoProvider.UserGuideUrl}\n詳細: 既定のブラウザーがありません。", message);
        Assert.Contains("Open user guide", File.ReadAllText(_temp.Combine("logs", "app.log")));
    }

    // ---------------------------------------------------------------- 表示の言語（設計書 F-16。実装計画書 21-1）

    private const string M32Japanese = "次の起動から表示の言語が切り替わります。\nThe display language will change the next time you start webDeza.";

    /// <summary>設定ファイルに書いてある Language（ファイルが無ければ "no file"）</summary>
    private string? SavedLanguage()
    {
        var path = _temp.Combine("settings.json");
        if (!File.Exists(path)) return "no file";
        return (string?)System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!["Language"];
    }

    [Fact]
    public void Language_StartsWithRunningLanguageChecked()
    {
        // テストは日本語で動かす（TestCulture）。設定が無ければ、今の画面の言語にチェックを付ける
        Assert.Equal("ja", _vm.RunningLanguage);
        Assert.Equal("ja", _vm.SelectedLanguage);
        Assert.True(_vm.IsJapaneseSelected);
        Assert.False(_vm.IsEnglishSelected);
        Assert.Null(_vm.Settings.Language);
    }

    [Fact]
    public void SelectLanguage_Other_SavesSettingAndShowsM32()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(_vm.SelectLanguageCommand.CanExecute("en"));

        _vm.SelectLanguageCommand.Execute("en");

        Assert.Equal("en", _vm.Settings.Language);
        Assert.Equal("en", SavedLanguage());
        Assert.Equal("en", _vm.SelectedLanguage);
        Assert.True(_vm.IsEnglishSelected);
        Assert.False(_vm.IsJapaneseSelected);
        Assert.Contains(nameof(MainViewModel.IsEnglishSelected), changed);
        Assert.Contains(nameof(MainViewModel.IsJapaneseSelected), changed);
        Assert.Equal("ja", _vm.RunningLanguage);              // 今の画面は変わらない（次の起動から）
        Assert.Equal(new[] { M32Japanese }, _dialogs.Infos);
        Assert.Contains("Display language selected: en", File.ReadAllText(_temp.Combine("logs", "app.log")));
    }

    [Fact]
    public void SelectLanguage_SameAsSelected_DoesNothing()
    {
        // クリックでメニューのチェックが外れても、選んである言語のチェックに戻すため、チェックの状態だけは知らせ直す
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.SelectLanguageCommand.Execute("ja");

        Assert.Equal(new[] { nameof(MainViewModel.IsJapaneseSelected), nameof(MainViewModel.IsEnglishSelected) }, changed);
        Assert.True(_vm.IsJapaneseSelected);

        Assert.Null(_vm.Settings.Language);                   // 選んでいないまま（Windows の表示言語に合わせる）
        Assert.Equal("no file", SavedLanguage());
        Assert.Empty(_dialogs.Infos);
    }

    [Fact]
    public void SelectLanguage_BackToRunningLanguage_SavesWithoutM32()
    {
        // 英語を選んでから日本語に戻すと、次の起動も日本語のまま。もう切り替わらないので M32 は出さない
        _vm.SelectLanguageCommand.Execute("en");
        _vm.SelectLanguageCommand.Execute("ja");

        Assert.Equal("ja", _vm.Settings.Language);
        Assert.Equal("ja", SavedLanguage());
        Assert.True(_vm.IsJapaneseSelected);
        Assert.Equal(new[] { M32Japanese }, _dialogs.Infos);  // 英語を選んだときの 1 回だけ

        _vm.SelectLanguageCommand.Execute("en");              // もう一度英語を選べば、また出す
        Assert.Equal(2, _dialogs.Infos.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fr")]
    [InlineData("EN")]
    public void SelectLanguage_UnknownLanguage_DoesNothing(string? language)
    {
        _vm.SelectLanguageCommand.Execute(language);

        Assert.Equal("ja", _vm.SelectedLanguage);
        Assert.Null(_vm.Settings.Language);
        Assert.Empty(_dialogs.Infos);
    }

    [Fact]
    public void SelectLanguage_SettingDiffersFromRunningLanguage_ChecksSetting()
    {
        // 起動のときは App が設定の言語を表示言語に入れるので、ふつうは同じになる。違っていても、チェックは次の起動で使う設定の言語に付ける
        File.WriteAllText(_temp.Combine("settings2.json"), """{ "Language": "en" }""");
        var vm = new MainViewModel(_formats, new SettingsService(_formats, _temp.Combine("settings2.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")));
        Assert.Equal("ja", vm.RunningLanguage);
        Assert.Equal("en", vm.SelectedLanguage);
        Assert.True(vm.IsEnglishSelected);

        vm.SelectLanguageCommand.Execute("ja");

        Assert.Equal("ja", vm.Settings.Language);
        Assert.Empty(_dialogs.Infos);                         // 今の画面の言語に戻したので出さない
    }

    // ---------------------------------------------------------------- V59: 画面のテーマ（メニュー［表示］→［テーマ］。設計書 F-12）

    private string? SavedTheme()
    {
        var path = _temp.Combine("settings.json");
        if (!File.Exists(path)) return "no file";
        return (string?)System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!["Theme"];
    }

    [Fact]
    public void Theme_NoSetting_IsDark()
    {
        // Q26 ②: 選んでいなければダーク
        Assert.Null(_vm.Settings.Theme);
        Assert.Equal("dark", _vm.SelectedTheme);
        Assert.Equal((true, false, false), (_vm.IsDarkThemeSelected, _vm.IsLightThemeSelected, _vm.IsSystemThemeSelected));
    }

    [Theory]
    [InlineData("""{ "Theme": "light" }""", "light")]
    [InlineData("""{ "Theme": "system" }""", "system")]
    [InlineData("""{ "Theme": "blue" }""", "dark")]           // 知らない値はダーク
    public void Theme_FromSetting(string json, string expected)
    {
        File.WriteAllText(_temp.Combine("settings2.json"), json);
        var vm = new MainViewModel(_formats, new SettingsService(_formats, _temp.Combine("settings2.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")));

        Assert.Equal(expected, vm.SelectedTheme);
    }

    [Theory]
    [InlineData("light", false, true, false)]
    [InlineData("system", false, false, true)]
    public void SelectTheme_Other_SwitchesAndSaves(string theme, bool dark, bool light, bool system)
    {
        // Q26 ③: その場で切り替え（App に頼む）、設定に保存する。メッセージは出さない
        var changed = new List<string?>();
        var requested = new List<string>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _vm.ThemeChangeRequested += (_, t) => requested.Add(t);
        Assert.True(_vm.SelectThemeCommand.CanExecute(theme));

        _vm.SelectThemeCommand.Execute(theme);

        Assert.Equal(new[] { theme }, requested);
        Assert.Equal(theme, _vm.Settings.Theme);
        Assert.Equal(theme, SavedTheme());
        Assert.Equal(theme, _vm.SelectedTheme);
        Assert.Equal((dark, light, system), (_vm.IsDarkThemeSelected, _vm.IsLightThemeSelected, _vm.IsSystemThemeSelected));
        Assert.Contains(nameof(MainViewModel.IsDarkThemeSelected), changed);
        Assert.Contains(nameof(MainViewModel.IsLightThemeSelected), changed);
        Assert.Contains(nameof(MainViewModel.IsSystemThemeSelected), changed);
        Assert.Empty(_dialogs.Infos);
        Assert.Contains($"Theme selected: {theme}", File.ReadAllText(_temp.Combine("logs", "app.log")));
    }

    [Fact]
    public void SelectTheme_BackToDark_SavesDark()
    {
        // ダークに戻したときも「選んだ」ものとして保存する（チェックはダークに移る）
        _vm.SelectThemeCommand.Execute("light");
        var requested = new List<string>();
        _vm.ThemeChangeRequested += (_, t) => requested.Add(t);

        _vm.SelectThemeCommand.Execute("dark");

        Assert.Equal(new[] { "dark" }, requested);
        Assert.Equal("dark", _vm.Settings.Theme);
        Assert.Equal("dark", SavedTheme());
        Assert.True(_vm.IsDarkThemeSelected);
        Assert.False(_vm.IsLightThemeSelected);
    }

    [Fact]
    public void SelectTheme_SameAsSelected_DoesNothing()
    {
        // クリックでメニューのチェックが外れても、選んであるテーマのチェックに戻すため、チェックの状態だけは知らせ直す
        var changed = new List<string?>();
        var requested = new List<string>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _vm.ThemeChangeRequested += (_, t) => requested.Add(t);

        _vm.SelectThemeCommand.Execute("dark");

        Assert.Equal(new[] { nameof(MainViewModel.IsDarkThemeSelected), nameof(MainViewModel.IsLightThemeSelected),
            nameof(MainViewModel.IsSystemThemeSelected) }, changed);
        Assert.Empty(requested);
        Assert.True(_vm.IsDarkThemeSelected);
        Assert.Null(_vm.Settings.Theme);                      // 選んでいないまま（ダーク）
        Assert.Equal("no file", SavedTheme());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("blue")]
    [InlineData("Light")]
    public void SelectTheme_UnknownTheme_DoesNothing(string? theme)
    {
        var requested = new List<string>();
        _vm.ThemeChangeRequested += (_, t) => requested.Add(t);

        _vm.SelectThemeCommand.Execute(theme);

        Assert.Empty(requested);
        Assert.Equal("dark", _vm.SelectedTheme);
        Assert.Null(_vm.Settings.Theme);
    }
}
