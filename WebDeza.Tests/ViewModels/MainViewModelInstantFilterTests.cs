using System.IO;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Services;
using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>
/// パラメーターの無いフィルターを、メニュー（と Ctrl+I）からすぐにかける（設計書 F-06、V46。実装計画書 14-2）
/// </summary>
public sealed class MainViewModelInstantFilterTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeFormat _fake = new("fake", ".fake");
    private readonly FakeFilter _panelFilter = new();
    private readonly InvertFilter _invert = new();
    private readonly MainViewModel _vm;

    public MainViewModelInstantFilterTests()
    {
        // B・G・R がすべて 10 の、不透明な 60×40 の画像（ネガポジ反転で 245 になる）
        var pixels = new byte[60 * 40 * 4];
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (10, 10, 10, 255);
        _fake.Image = ImageBuffer.Create(60, 40, pixels);

        var formats = new FormatRegistry();
        formats.Register(_fake);
        var filters = new FilterRegistry();
        filters.Register(_panelFilter);
        filters.Register(_invert);
        _vm = new MainViewModel(formats, new SettingsService(formats, _temp.Combine("settings.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")), filters: filters);
    }

    public void Dispose() => _temp.Dispose();

    private async Task<DocumentViewModel> OpenAsync()
    {
        var path = _temp.Combine("a.fake");
        File.WriteAllBytes(path, new byte[16]);
        await _vm.LoadAsync(path);
        return _vm.ActiveDocument!;
    }

    /// <summary>(x, y) の画素の赤（この画像では B・G・R が同じ値）</summary>
    private static byte At(ImageBuffer image, int x, int y) => image.Pixels[(y * image.Width + x) * 4 + 2];

    [Fact]
    public void Filters_ListsAllRegistered_PanelListsOnlyWithParameters()
    {
        Assert.Equal([_panelFilter, _invert], _vm.Filters);
        Assert.Equal([_panelFilter], _vm.FilterPanel.Filters);
    }

    [Fact]
    public async Task WithSelection_ChangesOnlyInside_KeepsSelection_AndPushesOneStep()
    {
        // V46: 選択範囲がある状態で実行
        var document = await OpenAsync();
        var selection = new PixelRect(10, 5, 20, 10);
        document.Selection = selection;

        await _vm.ApplyFilterCommand.ExecuteAsync(_invert);

        var image = document.Image;
        Assert.Equal(245, At(image, 10, 5));
        Assert.Equal(245, At(image, 29, 14));
        Assert.Equal(10, At(image, 9, 5));
        Assert.Equal(10, At(image, 30, 14));
        Assert.Equal(10, At(image, 10, 4));
        Assert.Equal(10, At(image, 29, 15));
        Assert.All(Enumerable.Range(0, 60 * 40), i => Assert.Equal(255, image.Pixels[i * 4 + 3])); // アルファは変わらない
        Assert.Equal(selection, document.Selection);
        Assert.Equal(1, document.History.UndoCount);
        Assert.Equal("ネガポジ反転", document.UndoName);
        Assert.Equal("元に戻す: ネガポジ反転(_U)", _vm.UndoHeader);
        // 履歴は範囲の画素だけを持つ（前後で 20×10×4×2 バイト）
        Assert.Equal(20L * 10 * 4 * 2, document.History.StoredBytes);
        Assert.Empty(_dialogs.Errors);

        // 元に戻すと、元の画像に戻る
        await _vm.UndoCommand.ExecuteAsync(null);
        Assert.All(Enumerable.Range(0, 60 * 40), i => Assert.Equal(10, At(document.Image, i % 60, i / 60)));
    }

    [Fact]
    public async Task WithoutSelection_ChangesWholeImage()
    {
        // V46: 選択範囲が無い状態で実行
        var document = await OpenAsync();
        Assert.Null(document.Selection);

        await _vm.ApplyFilterCommand.ExecuteAsync(_invert);

        Assert.All(Enumerable.Range(0, 60 * 40), i => Assert.Equal(245, At(document.Image, i % 60, i / 60)));
        Assert.Null(document.Selection);
        Assert.Equal("ネガポジ反転", document.UndoName);
    }

    [Fact]
    public async Task DisabledWithoutImage_WhileBusy_AndForFiltersWithParameters()
    {
        // V46: 画像が無い・確定中 → コマンドが無効
        Assert.False(_vm.ApplyFilterCommand.CanExecute(_invert));

        var document = await OpenAsync();
        Assert.True(_vm.ApplyFilterCommand.CanExecute(_invert));
        Assert.False(_vm.ApplyFilterCommand.CanExecute(null));
        // パラメーターのあるフィルターはすぐにはかけず、パラメーターの無いフィルターは編集パネルで選ばない
        Assert.False(_vm.ApplyFilterCommand.CanExecute(_panelFilter));
        Assert.False(_vm.SelectFilterCommand.CanExecute(_invert));
        Assert.True(_vm.SelectFilterCommand.CanExecute(_panelFilter));

        var gate = new ManualResetEventSlim();
        var editing = document.ApplyEditAsync("編集", (image, _) => { gate.Wait(TimeSpan.FromSeconds(10)); return image; },
            changedRegion: null, newSelection: null, resetView: false);
        Assert.True(_vm.IsBusy);
        Assert.False(_vm.ApplyFilterCommand.CanExecute(_invert));
        await _vm.ApplyFilterCommand.ExecuteAsync(_invert); // 呼ばれても何もしない
        gate.Set();
        await editing;

        Assert.Equal("編集", document.UndoName);
        Assert.Equal(1, document.History.UndoCount);
        Assert.True(_vm.ApplyFilterCommand.CanExecute(_invert));
    }

    [Fact]
    public async Task WhilePanelPreviews_EndsPreview_AndResetsPanelValues()
    {
        // V46: 編集パネルでプレビュー中に実行 → プレビューが終わり、パネルの値が既定値に戻る
        var document = await OpenAsync();
        var amount = (NumericParameterViewModel)_vm.FilterPanel.Parameters[0];
        amount.SliderValue = 77;
        await _vm.FilterPanel.PreviewTask;
        Assert.True(document.IsPreviewing);

        await _vm.ApplyFilterCommand.ExecuteAsync(_invert);
        await _vm.FilterPanel.PreviewTask;

        Assert.False(document.IsPreviewing);
        Assert.True(amount.IsDefault);
        Assert.False(_vm.FilterPanel.ApplyCommand.CanExecute(null));
        // かけるのは、パネルのフィルターをかける前の画像
        Assert.All(Enumerable.Range(0, 60 * 40), i => Assert.Equal(245, At(document.Image, i % 60, i / 60)));
        Assert.Equal("ネガポジ反転", document.UndoName);
    }

    [Fact]
    public async Task Failure_KeepsImage_AndShowsM28()
    {
        var failing = new FailingFilter();
        var formats = new FormatRegistry();
        formats.Register(_fake);
        var filters = new FilterRegistry();
        filters.Register(failing);
        var vm = new MainViewModel(formats, new SettingsService(formats, _temp.Combine("settings2.json")),
            _dialogs, new AppLog(_temp.Combine("logs", "app.log")), filters: filters);
        var path = _temp.Combine("b.fake");
        File.WriteAllBytes(path, new byte[16]);
        await vm.LoadAsync(path);
        var document = vm.ActiveDocument!;

        await vm.ApplyFilterCommand.ExecuteAsync(failing);

        Assert.Equal([Messages.M28_EditFailed("壊れた")], _dialogs.Errors);
        Assert.False(document.CanUndo);
        Assert.Equal(10, At(document.Image, 0, 0));
    }

    /// <summary>パラメーターが無く、かけると例外を投げるフィルター</summary>
    private sealed class FailingFilter : IImageFilter
    {
        public string Id => "failing";
        public string DisplayName => "失敗する";
        public IReadOnlyList<WebDeza.Imaging.Parameters.ParameterDescriptor> Parameters => [];
        public bool IsIdentity(WebDeza.Imaging.Parameters.ParameterValues values) => false;

        public ImageBuffer Apply(ImageBuffer source, WebDeza.Imaging.Parameters.ParameterValues values, FilterContext context)
            => throw new InvalidOperationException("壊れた");
    }
}
