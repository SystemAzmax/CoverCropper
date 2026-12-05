using System.IO;
using System.Text.Json.Nodes;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Wic;
using WebDeza.Models;
using WebDeza.Services;
using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>
/// 設定の書き出しと読み込み（メニュー［ファイル］→［設定］→［書き出し…］［読み込み…］。設計書 F-17。V55。実装計画書 22-5）
/// </summary>
public sealed class MainViewModelSettingsTransferTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 30, 0, TimeSpan.Zero);

    private readonly TempFolder _temp = new();
    private readonly FakeFormat _fake = new("fake", ".fake");
    private readonly FormatRegistry _formats = new();
    private readonly FilterRegistry _filters = new();
    private readonly FakeDialogs _dialogs = new();

    public MainViewModelSettingsTransferTests()
    {
        _formats.AddWicFormats();
        _formats.Register(_fake);
        _fake.Image = ImageBuffer.Create(120, 80, new byte[120 * 80 * 4]);
        _filters.Register(new FakeFilter());
    }

    public void Dispose() => _temp.Dispose();

    private string SettingsPath => _temp.Combine("settings.json");

    private string ExportPath => _temp.Combine("exported.json");

    private string LogText => File.ReadAllText(_temp.Combine("logs", "app.log"));

    private SettingsService Service() => new(_formats, SettingsPath, _filters);

    private MainViewModel CreateVm(AppSettings? settings = null)
    {
        if (settings is not null) Service().Save(settings);
        return new MainViewModel(_formats, Service(), _dialogs, new AppLog(_temp.Combine("logs", "app.log")),
            filters: _filters, time: new ManualTimeProvider(Now));
    }

    private AppSettings Saved() => Service().Load().Settings;

    /// <summary>書き出しのファイルを作る（別の PC の設定のつもり）</summary>
    private void WriteExportFile(AppSettings settings) => Service().ExportTo(settings, ExportPath);

    private static AppSettings OtherPcSettings() => new()
    {
        OutputFolder = @"Z:\web\out",
        LastOpenFolder = @"Z:\photos",
        Export = new ExportSettingsData { FormatId = "png", UseSizeLimit = true, SizeLimitKB = 200, Background = "#336699" },
        SelectionAspect = SelectionAspectData.Fixed(1, 1),
        ExportPresets = [new ExportPresetData { Name = "Web", FormatId = "jpeg", Options = ParameterValues.Empty.With("quality", 60) }],
        FilterPresets = [new FilterPresetData { Name = "強め", FilterId = "fake", Values = ParameterValues.Empty.With(FakeFilter.AmountKey, 200) }],
        WindowWidth = 2000,
        Language = "en",
    };

    /// <summary>読み込むダイアログで、指定したまとまりだけにチェックを付けて［読み込む］を押す</summary>
    private void ChooseInDialog(SettingsCategory categories)
        => _dialogs.OnSettingsCategoryDialog = dialog =>
        {
            foreach (var item in dialog.Items) item.IsChecked = categories.HasFlag(item.Category);
            return dialog.CanAccept;
        };

    // ---------------------------------------------------------------- 書き出し

    [Fact]
    public void ExportSettings_WritesFile_AndShowsM40()
    {
        var vm = CreateVm(new AppSettings { OutputFolder = @"D:\out", WindowWidth = 1500, Language = "ja" });
        _dialogs.ExportSettingsPath = ExportPath;

        vm.ExportSettingsCommand.Execute(null);

        Assert.Equal(new[] { "webDeza-settings_20261205.json" }, _dialogs.ExportSettingsRequests); // 名前の初めは今日の日付
        var json = JsonNode.Parse(File.ReadAllText(ExportPath))!.AsObject();
        Assert.Equal(@"D:\out", json["OutputFolder"]!.GetValue<string>());
        Assert.False(json.ContainsKey("WindowWidth"));
        Assert.False(json.ContainsKey("Language"));
        Assert.Equal("設定を書き出しました: exported.json", vm.StatusMessage);
        Assert.Contains($"Settings exported: {ExportPath}", LogText);
    }

    [Fact]
    public void ExportSettings_Cancel_DoesNothing()
    {
        var vm = CreateVm();

        vm.ExportSettingsCommand.Execute(null);

        Assert.Single(_dialogs.ExportSettingsRequests);
        Assert.False(File.Exists(ExportPath));
        Assert.Null(vm.StatusMessage);
    }

    [Fact]
    public void ExportSettings_CannotWrite_ShowsM36()
    {
        var vm = CreateVm();
        _dialogs.ExportSettingsPath = _temp.Combine("無いフォルダ", "a.json");

        vm.ExportSettingsCommand.Execute(null);

        var error = Assert.Single(_dialogs.Errors);
        Assert.StartsWith("設定を書き出せませんでした。（", error);
        Assert.Null(vm.StatusMessage);
        Assert.Contains("Settings export failed", LogText);
    }

    // ---------------------------------------------------------------- 読み込み

    [Fact]
    public void ImportSettings_DialogListsCategoriesInFile_AllChecked()
    {
        File.WriteAllText(ExportPath, """{ "Format": "webDeza-settings", "Version": 1, "Export": {}, "FilterPresets": [] }""");
        var vm = CreateVm();
        _dialogs.ImportSettingsPath = ExportPath;
        _dialogs.OnSettingsCategoryDialog = null; // ［キャンセル］
        var before = File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath) : null;

        vm.ImportSettingsCommand.Execute(null);

        var dialog = Assert.Single(_dialogs.SettingsCategoryDialogs);
        Assert.Equal(("設定の読み込み", "読み込む"), (dialog.Title, dialog.AcceptText));
        Assert.Equal(new[] { SettingsCategory.Export, SettingsCategory.FilterPresets }, dialog.Items.Select(i => i.Category));
        Assert.All(dialog.Items, i => Assert.True(i.IsChecked));
        Assert.Equal(before, File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath) : null); // キャンセルなら何も変えない
        Assert.Null(vm.StatusMessage);
    }

    [Fact]
    public void ImportSettings_SelectedOnly_SavesAndShowsM38()
    {
        WriteExportFile(OtherPcSettings());
        var vm = CreateVm(new AppSettings { OutputFolder = @"D:\out", WindowWidth = 1500, Language = "ja" });
        _dialogs.ImportSettingsPath = ExportPath;
        ChooseInDialog(SettingsCategory.Folders | SettingsCategory.ExportPresets);

        vm.ImportSettingsCommand.Execute(null);

        var saved = Saved();
        Assert.Equal((@"Z:\web\out", @"Z:\photos"), (saved.OutputFolder, saved.LastOpenFolder)); // 無いフォルダでも、そのまま
        Assert.Equal(new[] { "Web" }, saved.ExportPresets.Select(p => p.Name));
        Assert.Equal("jpeg", saved.Export.FormatId);          // 選ばなかったものは変わらない
        Assert.Empty(saved.FilterPresets);
        Assert.Equal((1500.0, "ja"), (saved.WindowWidth, saved.Language)); // ウィンドウと言語は読み込まない
        Assert.Equal("設定を読み込みました: 出力先と「開く」のフォルダ、保存のプリセット", vm.StatusMessage);
        Assert.Contains("Settings imported: Folders, ExportPresets", LogText);
    }

    [Fact]
    public async Task ImportSettings_SelectionAspect_UpdatesComboAndFitsSelections()
    {
        WriteExportFile(OtherPcSettings()); // 1:1
        var vm = CreateVm();
        var image = _temp.Combine("a.fake");
        File.WriteAllBytes(image, new byte[16]);
        await vm.OpenPathsAsync([image]);
        var document = vm.ActiveDocument!;
        document.Selection = new PixelRect(10, 10, 60, 30);
        _dialogs.ImportSettingsPath = ExportPath;
        ChooseInDialog(SettingsCategory.SelectionAspect);

        vm.ImportSettingsCommand.Execute(null);

        Assert.Equal("1:1", vm.SelectedAspect.Label);
        var selection = document.Selection!.Value;
        Assert.Equal(selection.Width, selection.Height); // 比率を選び替えたときと同じく、選択範囲を合わせる
        Assert.Equal(SelectionAspectData.FixedKind, Saved().SelectionAspect.Kind);
    }

    [Fact]
    public void ImportSettings_FilterPresets_RefreshesPanel()
    {
        WriteExportFile(OtherPcSettings());
        var vm = CreateVm();
        _dialogs.ImportSettingsPath = ExportPath;
        ChooseInDialog(SettingsCategory.FilterPresets);

        vm.ImportSettingsCommand.Execute(null);

        Assert.Equal(new[] { "強め" }, vm.FilterPanel.Presets.Select(p => p.Name));
        vm.FilterPanel.SelectedPreset = vm.FilterPanel.Presets[0];
        Assert.Equal(200L, vm.FilterPanel.Parameters[0].Value);
    }

    [Fact]
    public void ImportSettings_Export_NextExportDialogUsesImported_AndShowsM25()
    {
        WriteExportFile(OtherPcSettings());
        var json = JsonNode.Parse(File.ReadAllText(ExportPath))!;
        json["Export"]!["FormatId"] = "avif-plugin";
        File.WriteAllText(ExportPath, json.ToJsonString());
        var vm = CreateVm();
        _dialogs.ImportSettingsPath = ExportPath;
        ChooseInDialog(SettingsCategory.Export);

        vm.ImportSettingsCommand.Execute(null);

        Assert.Equal(("jpeg", 200L, "#336699"), (vm.Settings.Export.FormatId, vm.Settings.Export.SizeLimitKB, vm.Settings.Export.Background));
        Assert.Equal("設定を読み込みました: 保存の設定 ／ 形式「avif-plugin」が見つからないため、JPEG にしました。", vm.StatusMessage);
    }

    [Fact]
    public void ImportSettings_SkippedPresets_AreReported()
    {
        var current = new AppSettings
        {
            ExportPresets = Enumerable.Range(1, PresetName.MaxCount).Select(i => new ExportPresetData { Name = $"p{i}", FormatId = "jpeg" }).ToList(),
        };
        WriteExportFile(OtherPcSettings());
        var vm = CreateVm(current);
        _dialogs.ImportSettingsPath = ExportPath;
        ChooseInDialog(SettingsCategory.ExportPresets);

        vm.ImportSettingsCommand.Execute(null);

        Assert.Equal("設定を読み込みました: 保存のプリセット ／ プリセットは 100 件までのため、1 件は読み込みませんでした", vm.StatusMessage);
        Assert.Equal(PresetName.MaxCount, Saved().ExportPresets.Count);
    }

    [Theory]
    [InlineData("{ broken", "ファイルが壊れています")]
    [InlineData("""{ "OutputFolder": "D:\\out" }""", "webDeza の設定ファイルではありません")]
    [InlineData("""{ "Format": "webDeza-settings", "Version": 9 }""", "新しい版の webDeza で書き出したファイルです（版 9）")]
    public void ImportSettings_BadFile_ShowsM37(string content, string reason)
    {
        File.WriteAllText(ExportPath, content);
        var vm = CreateVm();
        _dialogs.ImportSettingsPath = ExportPath;

        vm.ImportSettingsCommand.Execute(null);

        Assert.Equal(new[] { $"設定を読み込めませんでした。（{reason}）" }, _dialogs.Errors);
        Assert.Empty(_dialogs.SettingsCategoryDialogs);
        Assert.Contains("Settings import failed", LogText);
    }

    [Fact]
    public void ImportSettings_CancelFileDialog_DoesNothing()
    {
        var vm = CreateVm();

        vm.ImportSettingsCommand.Execute(null);

        Assert.Equal(1, _dialogs.ImportSettingsRequests);
        Assert.Empty(_dialogs.SettingsCategoryDialogs);
    }

    [Fact]
    public void ExportAndImport_DisabledWhileBusy()
    {
        var vm = CreateVm();
        _dialogs.ExportSettingsPath = ExportPath;

        vm.IsBusy = true;

        Assert.False(vm.ExportSettingsCommand.CanExecute(null));
        Assert.False(vm.ImportSettingsCommand.CanExecute(null));
        vm.ExportSettingsCommand.Execute(null);
        Assert.Empty(_dialogs.ExportSettingsRequests);
        vm.IsBusy = false;
        Assert.True(vm.ExportSettingsCommand.CanExecute(null));
        Assert.True(vm.ImportSettingsCommand.CanExecute(null));
    }
}
