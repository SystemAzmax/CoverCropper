using System.IO;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Wic;
using WebDeza.Models;
using WebDeza.Services;
using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>
/// 設定の管理（メニュー［ファイル］→［設定］。設計書 F-17。V51。実装計画書 22-1 から）。
/// 既定値に戻す: 選んだまとまりだけを戻し、すぐに画面に反映して、設定を保存し、M33 を出す
/// </summary>
public sealed class MainViewModelSettingsTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeFormat _fake = new("fake", ".fake");
    private readonly FormatRegistry _formats = new();
    private readonly FakeDialogs _dialogs = new();

    public MainViewModelSettingsTests()
    {
        _formats.AddWicFormats();
        _formats.Register(_fake);
        _fake.Image = ImageBuffer.Create(120, 80, new byte[120 * 80 * 4]);
    }

    public void Dispose() => _temp.Dispose();

    private string SettingsPath => _temp.Combine("settings.json");

    /// <summary>どの項目も既定値と違う設定ファイルを書いてから、ViewModel を作る</summary>
    private MainViewModel CreateVmWithChangedSettings()
    {
        var service = new SettingsService(_formats, SettingsPath);
        service.Save(new AppSettings
        {
            OutputFolder = _temp.Path,
            LastOpenFolder = _temp.Path,
            Export = new ExportSettingsData { FormatId = "png", UseSizeLimit = true, SizeLimitKB = 200, Background = "#000000" },
            SelectionAspect = SelectionAspectData.Fixed(3, 4),
            WindowLeft = 100, WindowTop = 50, WindowWidth = 1500, WindowHeight = 950, WindowMaximized = true,
            ExportDialogWidth = 1200, ExportDialogHeight = 800, ExportPreviewSideBySide = false,
            Language = "en",
        });
        return new MainViewModel(_formats, service, _dialogs, new AppLog(_temp.Combine("logs", "app.log")));
    }

    /// <summary>保存された設定を読み直したもの</summary>
    private AppSettings Saved() => new SettingsService(_formats, SettingsPath).Load().Settings;

    /// <summary>ダイアログで、指定したまとまりにチェックを付けて［既定値に戻す］を押す</summary>
    private void ChooseInDialog(SettingsCategory categories)
        => _dialogs.OnSettingsCategoryDialog = dialog =>
        {
            foreach (var item in dialog.Items) item.IsChecked = categories.HasFlag(item.Category);
            return dialog.CanAccept;
        };

    private string CreateFile(string name)
    {
        var path = _temp.Combine(name);
        File.WriteAllBytes(path, new byte[16]);
        return path;
    }

    [Fact]
    public void ResetSettings_Cancel_ChangesNothing()
    {
        var vm = CreateVmWithChangedSettings();
        var before = File.ReadAllText(SettingsPath);
        _dialogs.OnSettingsCategoryDialog = null; // ［キャンセル］

        vm.ResetSettingsCommand.Execute(null);

        var dialog = Assert.Single(_dialogs.SettingsCategoryDialogs);
        Assert.Equal("既定値に戻す", dialog.Title);
        Assert.Equal("png", vm.Settings.Export.FormatId);
        Assert.Equal(before, File.ReadAllText(SettingsPath));
        Assert.Null(vm.StatusMessage);
    }

    [Fact]
    public void ResetSettings_Window_RequestsPlacementAndSaves()
    {
        var vm = CreateVmWithChangedSettings();
        int requested = 0;
        vm.WindowPlacementResetRequested += (_, _) =>
        {
            requested++;
            Assert.Null(Saved().WindowLeft); // ウィンドウが動く前に、設定は戻して保存してある
        };
        ChooseInDialog(SettingsCategory.Window);

        vm.ResetSettingsCommand.Execute(null);

        Assert.Equal(1, requested);
        var saved = Saved();
        Assert.Equal((null, null, null, null, false), (saved.WindowLeft, saved.WindowTop, saved.WindowWidth, saved.WindowHeight, saved.WindowMaximized));
        Assert.Equal((null, null, true), (saved.ExportDialogWidth, saved.ExportDialogHeight, saved.ExportPreviewSideBySide));
        Assert.Equal("png", saved.Export.FormatId);        // 選ばなかったまとまりは変わらない
        Assert.Equal(_temp.Path, saved.OutputFolder);
        Assert.Equal("en", saved.Language);                // 表示の言語は戻さない
        Assert.Equal("設定を既定値に戻しました: ウィンドウの位置と大きさ", vm.StatusMessage);
        Assert.Contains("Settings reset: Window", File.ReadAllText(_temp.Combine("logs", "app.log")));
    }

    [Fact]
    public void ResetSettings_FoldersAndExport_NextExportDialogUsesDefaults()
    {
        var vm = CreateVmWithChangedSettings();
        int requested = 0;
        vm.WindowPlacementResetRequested += (_, _) => requested++;
        ChooseInDialog(SettingsCategory.Folders | SettingsCategory.Export);

        vm.ResetSettingsCommand.Execute(null);

        Assert.Equal(0, requested);                        // ウィンドウは動かさない
        Assert.Null(vm.Settings.OutputFolder);             // 次の保存で M05
        Assert.Null(vm.Settings.LastOpenFolder);
        var export = vm.Settings.Export.ToExportSettings();
        Assert.Equal(("jpeg", null, new RgbColor(255, 255, 255)), (export.FormatId, export.SizeLimitBytes, export.Background));
        Assert.Equal(85, export.GetOptions("jpeg").Get<int>("quality"));
        var saved = Saved();
        Assert.Equal(("jpeg", (string?)null), (saved.Export.FormatId, saved.OutputFolder));
        Assert.Equal(1500, saved.WindowWidth);
        Assert.Equal("設定を既定値に戻しました: 出力先と「開く」のフォルダ、保存の設定", vm.StatusMessage);
    }

    [Fact]
    public async Task ResetSettings_SelectionAspect_ShowsFreeAndKeepsSelections()
    {
        var vm = CreateVmWithChangedSettings();
        await vm.OpenPathsAsync([CreateFile("a.fake")]);
        var document = vm.ActiveDocument!;
        document.Selection = new PixelRect(10, 10, 30, 40);  // 3:4
        Assert.Equal("3:4", vm.SelectedAspect.Label);
        Assert.True(vm.SwapAspectCommand.CanExecute(null));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        bool swapChanged = false;
        vm.SwapAspectCommand.CanExecuteChanged += (_, _) => swapChanged = true;
        ChooseInDialog(SettingsCategory.SelectionAspect);

        vm.ResetSettingsCommand.Execute(null);

        Assert.Same(vm.AspectOptions[0], vm.SelectedAspect); // 自由
        Assert.False(vm.IsCustomAspect);
        Assert.Equal(new[] { "自由", "元画像と同じ", "1:1", "4:3", "3:2", "16:9", "カスタム" }, vm.AspectOptions.Select(o => o.Label)); // 縦長の表示も戻す
        Assert.Contains(nameof(MainViewModel.SelectedAspect), changed);
        Assert.Contains(nameof(MainViewModel.IsCustomAspect), changed);
        Assert.True(swapChanged);
        Assert.False(vm.SwapAspectCommand.CanExecute(null));
        Assert.Equal(new PixelRect(10, 10, 30, 40), document.Selection); // 今の選択範囲はそのまま
        Assert.Equal(SelectionAspectData.FreeKind, Saved().SelectionAspect.Kind);
        Assert.Equal("設定を既定値に戻しました: 選択範囲の比率", vm.StatusMessage);
    }

    [Fact]
    public void ResetSettings_CustomAspect_BecomesFreeAndCustomRestartsFromOneToOne()
    {
        var vm = CreateVmWithChangedSettings();
        vm.SelectedAspect = vm.AspectOptions.Single(o => o.Label == "カスタム");
        vm.CustomAspectWidthText = "5";
        vm.CustomAspectHeightText = "2";
        ChooseInDialog(SettingsCategory.SelectionAspect);

        vm.ResetSettingsCommand.Execute(null);

        Assert.Same(vm.AspectOptions[0], vm.SelectedAspect);
        Assert.Equal(("1", "1"), (vm.CustomAspectWidthText, vm.CustomAspectHeightText)); // 起動したときと同じ
    }

    [Fact]
    public void ResetSettings_WhileBusy_CannotExecute()
    {
        var vm = CreateVmWithChangedSettings();
        Assert.True(vm.ResetSettingsCommand.CanExecute(null));
        bool notified = false;
        vm.ResetSettingsCommand.CanExecuteChanged += (_, _) => notified = true;

        vm.IsBusy = true; // 読み込み中・編集の確定中

        Assert.True(notified);
        Assert.False(vm.ResetSettingsCommand.CanExecute(null));
        vm.ResetSettingsCommand.Execute(null);
        Assert.Empty(_dialogs.SettingsCategoryDialogs);

        vm.IsBusy = false;
        Assert.True(vm.ResetSettingsCommand.CanExecute(null));
    }

    [Fact]
    public void ResetSettings_WithoutDocuments_CanExecute()
    {
        // 画像が無くても選べる
        var vm = CreateVmWithChangedSettings();
        ChooseInDialog(SettingsCategory.Export);

        Assert.True(vm.ResetSettingsCommand.CanExecute(null));
        vm.ResetSettingsCommand.Execute(null);

        Assert.Equal("jpeg", vm.Settings.Export.FormatId);
    }

    [Fact]
    public void FilterPresets_AreSharedWithSettings_AndResetClearsPanel()
    {
        // V54: 編集パネルで保存したフィルターのプリセットは、すぐに設定ファイルに書く。既定値に戻すと、パネルの選択欄も空になる
        var filters = new FilterRegistry();
        filters.Register(new FakeFilter());
        var vm = new MainViewModel(_formats, new SettingsService(_formats, SettingsPath, filters), _dialogs,
            new AppLog(_temp.Combine("logs", "app.log")), filters: filters);
        var panel = vm.FilterPanel;
        ((NumericParameterViewModel)panel.Parameters[0]).SliderValue = 40;
        _dialogs.OnNameInputDialog = input => { input.Name = "弱め"; return true; };

        panel.SavePresetCommand.Execute(null);

        Assert.Equal(new[] { "弱め" }, vm.Settings.FilterPresets.Select(p => p.Name));
        var saved = Assert.Single(Saved().FilterPresets);
        Assert.Equal(("弱め", "fake", 40), (saved.Name, saved.FilterId, saved.Values!.Get<int>(FakeFilter.AmountKey)));
        Assert.Same(panel.Presets[0], panel.SelectedPreset);

        ChooseInDialog(SettingsCategory.FilterPresets);
        vm.ResetSettingsCommand.Execute(null);

        Assert.Empty(vm.Settings.FilterPresets);
        Assert.Empty(Saved().FilterPresets);
        Assert.Empty(panel.Presets);
        Assert.Null(panel.SelectedPreset);
        Assert.Equal("設定を既定値に戻しました: フィルターのプリセット", vm.StatusMessage);

        panel.SavePresetCommand.Execute(null); // 戻した後も、設定の新しいリストに保存する
        Assert.Single(Saved().FilterPresets);
    }
}
