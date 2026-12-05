using System.IO;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Editing;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Wic;
using WebDeza.Models;
using WebDeza.Services;
using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>
/// 保存のダイアログのプリセット（設計書 F-17・F-08・4.6。V53。実装計画書 22-3）。
/// 選ぶと形式・オプション・品質の決め方と上限・背景色がその値になり、値を変えると選択欄が空になる。保存・上書き（M34）・削除（M35）
/// </summary>
public sealed class ExportDialogPresetTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 10, 30, 0, TimeSpan.Zero);

    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FormatRegistry _formats = new();
    private readonly string _source;
    private readonly string _output;
    private readonly List<ExportPresetData> _presets = new();
    private int _presetsChangedCount;

    public ExportDialogPresetTests()
    {
        _formats.AddWicFormats();
        _source = _temp.Combine("photo.png");
        File.WriteAllBytes(_source, [1, 2, 3]);
        _output = _temp.Combine("out");
        Directory.CreateDirectory(_output);
    }

    public void Dispose() => _temp.Dispose();

    private static ExportSettings Jpeg => new(WicFormats.JpegId, new Dictionary<string, ParameterValues>(), null, new RgbColor(255, 255, 255));

    private static ParameterValues QualityValues(int quality) => ParameterValues.Empty.With(WicFormats.QualityKey, quality);

    private ExportDialogViewModel CreateDialog(IReadOnlyList<DocumentViewModel>? batch = null)
    {
        var image = ImageBuffer.Create(40, 30, new byte[40 * 30 * 4]);
        var log = new AppLog(_temp.Combine("logs", "app.log"));
        var document = new DocumentViewModel(_source, image, DisplayImage.Create(image), 3, (_, _) => null, _dialogs, log);
        return new ExportDialogViewModel(document, _output, Jpeg, new ExportService(_formats, new ManualTimeProvider(Now)), _dialogs, log,
            batchDocuments: batch is null ? null : [document, .. batch], presets: _presets, presetsChanged: () => _presetsChangedCount++);
    }

    private static NumericParameterViewModel Quality(ExportDialogViewModel dialog)
        => (NumericParameterViewModel)dialog.Options.Single(o => o.Key == WicFormats.QualityKey);

    private static IImageFormat Format(ExportDialogViewModel dialog, string id) => dialog.Formats.Single(f => f.Id == id);

    /// <summary>名前を入れるダイアログで、name を入れて［OK］を押す</summary>
    private void EnterName(string name)
        => _dialogs.OnNameInputDialog = input =>
        {
            input.Name = name;
            return input.CanAccept;
        };

    private static ExportPresetData Png(string name = "透過 PNG") => new()
    {
        Name = name, FormatId = WicFormats.PngId, Options = ParameterValues.Empty.With(WicFormats.InterlaceKey, true), Background = "#000000",
    };

    private static ExportPresetData Web(string name = "Web 用") => new()
    {
        Name = name, FormatId = WicFormats.JpegId, Options = QualityValues(60), UseSizeLimit = true, SizeLimitKB = 150, Background = "#336699",
    };

    // ---------------------------------------------------------------- 一覧と選ぶ

    [Fact]
    public void Presets_HideUnregisteredFormats_AndNothingIsSelectedAtFirst()
    {
        _presets.AddRange([Web(), new ExportPresetData { Name = "AVIF", FormatId = "avif-plugin" }, Png()]);

        var dialog = CreateDialog();

        Assert.Equal(new[] { "Web 用", "透過 PNG" }, dialog.Presets.Select(p => p.Name)); // 保存した順。登録されていない形式は出さない
        Assert.Equal("Web 用", dialog.Presets[0].ToString()); // 選択欄の項目の名前（読み上げ）
        Assert.Null(dialog.SelectedPreset);
        Assert.True(dialog.SavePresetCommand.CanExecute(null));
        Assert.False(dialog.DeletePresetCommand.CanExecute(null));
    }

    [Fact]
    public void Selecting_AppliesValues_ButKeepsOutputFolder()
    {
        _presets.AddRange([Png(), Web()]);
        var dialog = CreateDialog();
        var changed = new List<string?>();
        dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        dialog.SelectedPreset = dialog.Presets[1]; // Web 用（JPEG・品質 60・上限 150 KB・#336699）

        Assert.Same(dialog.Presets[1], dialog.SelectedPreset);
        var s = dialog.Settings;
        Assert.Equal((WicFormats.JpegId, 150L * 1024, new RgbColor(0x33, 0x66, 0x99)), (s.FormatId, s.SizeLimitBytes, s.Background));
        Assert.Equal(QualityValues(60), s.GetOptions(WicFormats.JpegId));
        Assert.True(dialog.UseSizeLimit);
        Assert.Equal("150", dialog.SizeLimitText);
        Assert.True(Quality(dialog).IsReadOnly);             // 上限のときは、品質の入力欄は読み取り専用
        Assert.Equal(_output, dialog.OutputFolder);          // 出力先は変えない
        Assert.Equal("photo_20261117_103000.jpg", dialog.FileName);
        Assert.Contains(nameof(ExportDialogViewModel.UseSizeLimit), changed);
        Assert.Contains(nameof(ExportDialogViewModel.SizeLimitText), changed);
        Assert.Contains(nameof(ExportDialogViewModel.Settings), changed);
        Assert.True(dialog.DeletePresetCommand.CanExecute(null));

        dialog.SelectedPreset = dialog.Presets[0]; // 透過 PNG
        Assert.Equal(WicFormats.PngId, dialog.SelectedFormat!.Id);
        Assert.Equal(ParameterValues.Empty.With(WicFormats.InterlaceKey, true), dialog.Settings.GetOptions(WicFormats.PngId));
        Assert.Equal("#000000", dialog.Background.ColorText);
        Assert.Equal("photo_20261117_103000.png", dialog.FileName); // 拡張子は形式に合わせる
    }

    [Fact]
    public void Selecting_SameFormat_ReplacesOptions_AndKeepsOtherFormatsOptions()
    {
        _presets.Add(Web());
        var dialog = CreateDialog();
        dialog.SelectedFormat = Format(dialog, WicFormats.PngId);
        dialog.Options.Single(o => o.Key == WicFormats.InterlaceKey).SetValue(true);
        dialog.SelectedFormat = Format(dialog, WicFormats.JpegId);
        Quality(dialog).SliderValue = 90;

        dialog.SelectedPreset = dialog.Presets[0];

        Assert.Equal(60L, Quality(dialog).Value);                                              // 同じ形式でも、プリセットの値にする
        Assert.Equal(ParameterValues.Empty.With(WicFormats.InterlaceKey, true), dialog.Settings.GetOptions(WicFormats.PngId)); // ほかの形式の値は覚えたまま
    }

    [Fact]
    public void Selecting_QualityMode_RestoresUserQuality()
    {
        // 上限のプリセットから品質のプリセットに替えると、品質の入力欄が使えるようになり、プリセットの品質が出る
        _presets.AddRange([Web(), new ExportPresetData { Name = "高画質", FormatId = WicFormats.JpegId, Options = QualityValues(95) }]);
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[0];

        dialog.SelectedPreset = dialog.Presets[1];

        Assert.False(dialog.UseSizeLimit);
        Assert.False(Quality(dialog).IsReadOnly);
        Assert.Equal(95L, Quality(dialog).Value);
        Assert.Null(dialog.Settings.SizeLimitBytes);
        Assert.Equal(300, dialog.SizeLimitKB); // 上限の値も、プリセットのもの（高画質は既定の 300 KB）
    }

    [Theory]
    [InlineData("format")]
    [InlineData("background")]
    [InlineData("sizeLimit")]
    [InlineData("mode")]
    public void ChangingValue_ClearsSelection(string what)
    {
        _presets.Add(Web());
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[0];

        switch (what)
        {
            case "format": dialog.SelectedFormat = Format(dialog, WicFormats.PngId); break;
            case "background": dialog.Background.SetValue("#FFFFFF"); break;
            case "sizeLimit": dialog.SizeLimitText = "200"; break;
            case "mode": dialog.UseQuality = true; break;
        }

        Assert.Null(dialog.SelectedPreset);
        Assert.False(dialog.DeletePresetCommand.CanExecute(null));
    }

    [Fact]
    public void ChangingQualityOption_ClearsSelection()
    {
        _presets.Add(new ExportPresetData { Name = "高画質", FormatId = WicFormats.JpegId, Options = QualityValues(95) });
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[0];

        Quality(dialog).SliderValue = 80;

        Assert.Null(dialog.SelectedPreset);
    }

    [Fact]
    public void SameValueInput_KeepsSelection()
    {
        // 同じ値を入れ直しただけ（上限の欄で Enter など）なら、選択欄は空にしない
        _presets.Add(Web());
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[0];

        dialog.SizeLimitText = "150";
        dialog.UseSizeLimit = true;

        Assert.Same(dialog.Presets[0], dialog.SelectedPreset);
    }

    // ---------------------------------------------------------------- 保存

    [Fact]
    public void SavePreset_SavesCurrentValues_WritesSettings_AndSelectsIt()
    {
        var dialog = CreateDialog();
        dialog.SelectedFormat = Format(dialog, WicFormats.JpegId);
        Quality(dialog).SliderValue = 70;
        dialog.SizeLimitText = "250";
        dialog.Background.SetValue("#112233");
        EnterName("  夏のブログ  ");

        dialog.SavePresetCommand.Execute(null);

        var input = Assert.Single(_dialogs.NameInputDialogs);
        Assert.Equal(("保存のプリセットを保存", "プリセットの名前"), (input.Title, input.Label));
        var saved = Assert.Single(_presets);
        Assert.Equal(("夏のブログ", WicFormats.JpegId, QualityValues(70), false, 250L, "#112233"),
            (saved.Name, saved.FormatId, saved.Options!, saved.UseSizeLimit, saved.SizeLimitKB, saved.Background));
        Assert.Equal(1, _presetsChangedCount);              // ［保存］を押さなくても、設定に書く
        Assert.Same(saved, dialog.SelectedPreset);
        Assert.Equal(new[] { "夏のブログ" }, dialog.Presets.Select(p => p.Name));
        Assert.Equal(_output, dialog.OutputFolder);
        Assert.Contains("Export preset saved: 夏のブログ", File.ReadAllText(_temp.Combine("logs", "app.log")));
    }

    [Fact]
    public void SavePreset_InSizeLimitMode_SavesUserQualityNotFoundQuality()
    {
        // 上限のときに入力欄に出ている「探した品質」ではなく、利用者が決めた品質を保存する
        var dialog = CreateDialog();
        Quality(dialog).SliderValue = 77;
        dialog.UseSizeLimit = true;
        EnterName("上限");

        dialog.SavePresetCommand.Execute(null);

        var saved = Assert.Single(_presets);
        Assert.Equal((QualityValues(77), true), (saved.Options!, saved.UseSizeLimit));
    }

    [Fact]
    public void SavePreset_Cancel_SavesNothing()
    {
        var dialog = CreateDialog();
        _dialogs.OnNameInputDialog = null;

        dialog.SavePresetCommand.Execute(null);

        Assert.Empty(_presets);
        Assert.Equal(0, _presetsChangedCount);
    }

    [Fact]
    public void SavePreset_SelectedPresetNameIsInitialName()
    {
        _presets.Add(Web());
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[0];
        _dialogs.OnNameInputDialog = null;

        dialog.SavePresetCommand.Execute(null);

        Assert.Equal("Web 用", Assert.Single(_dialogs.NameInputDialogs).Name);
    }

    [Fact]
    public void SavePreset_SameName_ConfirmsWithM34_AndOverwritesInPlace()
    {
        _presets.AddRange([Png(), Web(), Png("ほか")]);
        var dialog = CreateDialog();
        dialog.SelectedFormat = Format(dialog, WicFormats.BmpId);
        EnterName("web 用"); // 大文字と小文字は区別しない

        dialog.SavePresetCommand.Execute(null);

        Assert.Equal(new[] { "「Web 用」というプリセットは既にあります。上書きしますか？" }, _dialogs.Confirmations);
        Assert.Equal(new[] { "透過 PNG", "web 用", "ほか" }, _presets.Select(p => p.Name)); // 並びの位置は変えない。名前は入れたもの
        Assert.Equal(WicFormats.BmpId, _presets[1].FormatId);
        Assert.Same(_presets[1], dialog.SelectedPreset);
        Assert.Equal(1, _presetsChangedCount);
    }

    [Fact]
    public void SavePreset_SameName_No_SavesNothing()
    {
        _presets.Add(Web());
        var dialog = CreateDialog();
        dialog.SelectedFormat = Format(dialog, WicFormats.BmpId);
        EnterName("Web 用");
        _dialogs.ConfirmAnswer = false;

        dialog.SavePresetCommand.Execute(null);

        Assert.Single(_dialogs.Confirmations);
        Assert.Equal(WicFormats.JpegId, Assert.Single(_presets).FormatId);
        Assert.Equal(0, _presetsChangedCount);
        Assert.Null(dialog.SelectedPreset);
    }

    [Fact]
    public void SavePreset_SameNameAsHiddenPreset_AlsoConfirms()
    {
        // 登録されていない形式のプリセット（画面に出ない）とも、名前は重ならない
        _presets.Add(new ExportPresetData { Name = "AVIF", FormatId = "avif-plugin" });
        var dialog = CreateDialog();
        EnterName("AVIF");

        dialog.SavePresetCommand.Execute(null);

        Assert.Single(_dialogs.Confirmations);
        Assert.Equal(WicFormats.JpegId, Assert.Single(_presets).FormatId);
        Assert.Equal(new[] { "AVIF" }, dialog.Presets.Select(p => p.Name)); // 上書きしたので、画面に出るようになる
    }

    [Fact]
    public void SavePreset_At100_NewNameShowsM39_ButOverwriteIsAllowed()
    {
        _presets.AddRange(Enumerable.Range(1, PresetName.MaxCount).Select(i => Web($"p{i}")));
        var dialog = CreateDialog();
        EnterName("新しい名前");

        dialog.SavePresetCommand.Execute(null);

        Assert.Equal(new[] { "プリセットは 100 件まで保存できます。使わないプリセットを削除してから保存してください。" }, _dialogs.Warnings);
        Assert.Equal(PresetName.MaxCount, _presets.Count);
        Assert.Equal(0, _presetsChangedCount);

        EnterName("p100");
        dialog.SavePresetCommand.Execute(null);
        Assert.Equal(PresetName.MaxCount, _presets.Count);
        Assert.Equal(1, _presetsChangedCount);
    }

    // ---------------------------------------------------------------- 削除

    [Fact]
    public void DeletePreset_ConfirmsWithM35_RemovesIt_AndKeepsValues()
    {
        _presets.AddRange([Png(), Web()]);
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[1];
        var before = dialog.Settings;

        dialog.DeletePresetCommand.Execute(null);

        Assert.Equal(new[] { "プリセット「Web 用」を削除しますか？" }, _dialogs.Confirmations);
        Assert.Equal(new[] { "透過 PNG" }, _presets.Select(p => p.Name));
        Assert.Equal(new[] { "透過 PNG" }, dialog.Presets.Select(p => p.Name));
        Assert.Null(dialog.SelectedPreset);
        Assert.Equal(before, dialog.Settings);           // 今の値は変えない
        Assert.Equal(1, _presetsChangedCount);
        Assert.False(dialog.DeletePresetCommand.CanExecute(null));
    }

    [Fact]
    public void DeletePreset_No_KeepsIt()
    {
        _presets.Add(Web());
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[0];
        _dialogs.ConfirmAnswer = false;

        dialog.DeletePresetCommand.Execute(null);

        Assert.Single(_presets);
        Assert.Same(dialog.Presets[0], dialog.SelectedPreset);
        Assert.Equal(0, _presetsChangedCount);
    }

    // ---------------------------------------------------------------- 一括保存・保存中

    [Fact]
    public void BatchDialog_CanUsePresets()
    {
        _presets.Add(Web());
        var image = ImageBuffer.Create(10, 10, new byte[10 * 10 * 4]);
        var other = new DocumentViewModel(_temp.Combine("b.png"), image, DisplayImage.Create(image), 3, (_, _) => null, _dialogs,
            new AppLog(_temp.Combine("logs", "app.log")));
        var dialog = CreateDialog([other]);

        dialog.SelectedPreset = dialog.Presets[0];

        Assert.True(dialog.IsBatch);
        Assert.Equal(150L * 1024, dialog.Settings.SizeLimitBytes);
    }

    [Fact]
    public void WhileSaving_PresetCommandsAreDisabled()
    {
        _presets.Add(Web());
        var dialog = CreateDialog();
        dialog.SelectedPreset = dialog.Presets[0];

        dialog.IsSaving = true;

        Assert.False(dialog.SavePresetCommand.CanExecute(null));
        Assert.False(dialog.DeletePresetCommand.CanExecute(null));
    }

    [Fact]
    public void WithoutPresetList_StartsEmpty()
    {
        // 今までどおりプリセットを渡さずに作ると、空から始める（保存は、渡されたリストが無いのでダイアログの中だけ）
        var image = ImageBuffer.Create(10, 10, new byte[10 * 10 * 4]);
        var log = new AppLog(_temp.Combine("logs", "app.log"));
        var document = new DocumentViewModel(_source, image, DisplayImage.Create(image), 3, (_, _) => null, _dialogs, log);
        var dialog = new ExportDialogViewModel(document, _output, Jpeg, new ExportService(_formats), _dialogs, log);

        Assert.Empty(dialog.Presets);
        EnterName("a");
        dialog.SavePresetCommand.Execute(null);
        Assert.Equal(new[] { "a" }, dialog.Presets.Select(p => p.Name));
    }
}
