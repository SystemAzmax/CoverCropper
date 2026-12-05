using System.IO;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;
using WebDeza.Models;
using WebDeza.Services;
using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>
/// 編集パネルの「フィルター」のプリセット（設計書 F-17・F-06・4.1。V54。実装計画書 22-4）。
/// 選択欄には今のフィルターのものだけを出し、選ぶと値がその値になってプレビューが出る。値を変える・［リセット］・［適用］で選択欄が空になる
/// </summary>
public sealed class FilterPanelPresetTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeFilter _filter = new();
    private readonly FakeFilter _other = new("other");
    private readonly FilterRegistry _filters = new();
    private List<FilterPresetData> _presets = new();
    private int _presetsChangedCount;

    public FilterPanelPresetTests()
    {
        _filters.Register(_filter);
        _filters.Register(_other);
    }

    public void Dispose() => _temp.Dispose();

    private string LogFile => _temp.Combine("logs", "app.log");

    private DocumentViewModel CreateDocument()
    {
        var image = ImageBuffer.Create(60, 40, new byte[60 * 40 * 4]);
        return new DocumentViewModel(@"C:\images\photo.png", image, DisplayImage.Create(image), 0, (_, _) => null, _dialogs, new AppLog(LogFile));
    }

    private FilterPanelViewModel CreatePanel(DocumentViewModel? document = null)
        => new(_filters, new AppLog(LogFile), dialogs: _dialogs, presets: () => _presets, presetsChanged: () => _presetsChangedCount++)
        {
            Document = document,
        };

    private static NumericParameterViewModel Amount(FilterPanelViewModel panel) => (NumericParameterViewModel)panel.Parameters[0];

    private static FilterPresetData Preset(string name, int amount, string filterId = "fake")
        => new() { Name = name, FilterId = filterId, Values = ParameterValues.Empty.With(FakeFilter.AmountKey, amount) };

    /// <summary>名前を入れるダイアログで、name を入れて［OK］を押す</summary>
    private void EnterName(string name)
        => _dialogs.OnNameInputDialog = input =>
        {
            input.Name = name;
            return input.CanAccept;
        };

    // ---------------------------------------------------------------- 一覧と選ぶ

    [Fact]
    public void Presets_OnlyForSelectedFilter_InSavedOrder()
    {
        _presets.AddRange([Preset("強め", 200), Preset("ほか", 10, "other"), Preset("弱め", 30), Preset("外した", 5, "plugin-filter")]);
        var panel = CreatePanel();

        Assert.Equal(new[] { "強め", "弱め" }, panel.Presets.Select(p => p.Name));
        Assert.Equal("強め", panel.Presets[0].ToString()); // 選択欄の項目の名前（読み上げ）
        Assert.Null(panel.SelectedPreset);
        Assert.True(panel.SavePresetCommand.CanExecute(null));
        Assert.False(panel.DeletePresetCommand.CanExecute(null));

        var changed = new List<string?>();
        panel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        panel.SelectedFilter = _other; // フィルターを切り替えると、そのフィルターのものだけになる

        Assert.Equal(new[] { "ほか" }, panel.Presets.Select(p => p.Name));
        Assert.Contains(nameof(FilterPanelViewModel.Presets), changed);
    }

    [Fact]
    public async Task Selecting_SetsValues_AndShowsPreview()
    {
        _presets.Add(Preset("強め", 200));
        var document = CreateDocument();
        var panel = CreatePanel(document);

        panel.SelectedPreset = panel.Presets[0];
        await panel.PreviewTask;

        Assert.Same(panel.Presets[0], panel.SelectedPreset);
        Assert.Equal(200L, Amount(panel).Value);
        Assert.True(document.IsPreviewing);
        Assert.Equal(200, document.Display.Image.Pixels[0]);
        Assert.Equal(0, document.History.UndoCount); // 確定は［適用］で（今と同じ）
        Assert.True(panel.ApplyCommand.CanExecute(null));
        Assert.True(panel.DeletePresetCommand.CanExecute(null));
    }

    [Fact]
    public void Selecting_OutOfRangeOrMissingValues_UsesNormalizedValues()
    {
        _presets.AddRange([Preset("範囲外", 999), new FilterPresetData { Name = "値なし", FilterId = "fake" }]);
        var panel = CreatePanel();

        panel.SelectedPreset = panel.Presets[0];
        Assert.Equal(255L, Amount(panel).Value); // 記述に合わせる（範囲に丸める）

        panel.SelectedPreset = panel.Presets[1];
        Assert.True(Amount(panel).IsDefault);
        Assert.Same(panel.Presets[1], panel.SelectedPreset);
    }

    [Fact]
    public async Task Selecting_EndsRest_AfterImageChanged()
    {
        // 適用した後（休んでいる）でも、プリセットを選ぶとプレビューが出る
        _presets.Add(Preset("強め", 200));
        var document = CreateDocument();
        var panel = CreatePanel(document);
        Amount(panel).SliderValue = 50;
        await panel.ApplyCommand.ExecuteAsync(null);
        Assert.True(panel.IsResting);

        panel.SelectedPreset = panel.Presets[0];
        await panel.PreviewTask;

        Assert.False(panel.IsResting);
        Assert.True(document.IsPreviewing);
    }

    [Fact]
    public void ChangingValue_ClearsSelection()
    {
        _presets.Add(Preset("強め", 200));
        var panel = CreatePanel(CreateDocument());
        panel.SelectedPreset = panel.Presets[0];

        Amount(panel).SliderValue = 100;

        Assert.Null(panel.SelectedPreset);
        Assert.False(panel.DeletePresetCommand.CanExecute(null));
        Assert.Equal(100L, Amount(panel).Value);
    }

    [Fact]
    public void Reset_ClearsSelection()
    {
        _presets.Add(Preset("強め", 200));
        var panel = CreatePanel(CreateDocument());
        panel.SelectedPreset = panel.Presets[0];

        panel.ResetCommand.Execute(null);

        Assert.Null(panel.SelectedPreset);
        Assert.True(Amount(panel).IsDefault);
    }

    [Fact]
    public async Task Apply_ResetsValues_AndClearsSelection()
    {
        _presets.Add(Preset("強め", 200));
        var document = CreateDocument();
        var panel = CreatePanel(document);
        panel.SelectedPreset = panel.Presets[0];

        await panel.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(1, document.History.UndoCount);
        Assert.All(document.Image.Pixels, p => Assert.Equal(200, p));
        Assert.True(Amount(panel).IsDefault); // ［適用］の後に値が既定値に戻るのは今のまま（Q22 ②）
        Assert.Null(panel.SelectedPreset);
    }

    [Fact]
    public void SwitchingFilterOrDocument_ClearsSelection()
    {
        _presets.Add(Preset("強め", 200));
        var panel = CreatePanel(CreateDocument());
        panel.SelectedPreset = panel.Presets[0];

        panel.Document = CreateDocument();
        Assert.Null(panel.SelectedPreset);

        panel.SelectedPreset = panel.Presets[0];
        panel.SelectedFilter = _other;
        Assert.Null(panel.SelectedPreset);
        panel.SelectedFilter = _filter;
        Assert.Null(panel.SelectedPreset); // 戻しても、値は既定値で選択欄は空
        Assert.True(Amount(panel).IsDefault);
    }

    // ---------------------------------------------------------------- 保存

    [Fact]
    public void SavePreset_SavesCurrentValues_ForSelectedFilter_AndSelectsIt()
    {
        var panel = CreatePanel(CreateDocument());
        Amount(panel).SliderValue = 120;
        EnterName("  ほどほど  ");

        panel.SavePresetCommand.Execute(null);

        var input = Assert.Single(_dialogs.NameInputDialogs);
        Assert.Equal(("フィルターのプリセットを保存", "プリセットの名前"), (input.Title, input.Label));
        var saved = Assert.Single(_presets);
        Assert.Equal(("ほどほど", "fake", ParameterValues.Empty.With(FakeFilter.AmountKey, 120)), (saved.Name, saved.FilterId, saved.Values!));
        Assert.Equal(1, _presetsChangedCount);
        Assert.Same(saved, panel.SelectedPreset);
        Assert.Equal(120L, Amount(panel).Value); // 値は変えない
        Assert.Contains("Filter preset saved: ほどほど (fake)", File.ReadAllText(LogFile));
    }

    [Fact]
    public void SavePreset_WithoutImage_IsAllowed()
    {
        // 画像が無くても、値を決めて保存できる（編集パネルは画像が無いと使えないが、ViewModel では止めない）
        var panel = CreatePanel();
        EnterName("a");

        panel.SavePresetCommand.Execute(null);

        Assert.Single(_presets);
    }

    [Fact]
    public void SavePreset_Cancel_SavesNothing()
    {
        var panel = CreatePanel();
        _dialogs.OnNameInputDialog = null;

        panel.SavePresetCommand.Execute(null);

        Assert.Empty(_presets);
        Assert.Equal(0, _presetsChangedCount);
    }

    [Fact]
    public void SavePreset_SelectedPresetNameIsInitialName()
    {
        _presets.Add(Preset("強め", 200));
        var panel = CreatePanel();
        panel.SelectedPreset = panel.Presets[0];
        _dialogs.OnNameInputDialog = null;

        panel.SavePresetCommand.Execute(null);

        Assert.Equal("強め", Assert.Single(_dialogs.NameInputDialogs).Name);
    }

    [Fact]
    public void SavePreset_SameNameInSameFilter_ConfirmsWithM34_AndOverwritesInPlace()
    {
        _presets.AddRange([Preset("a", 1), Preset("Web", 200), Preset("b", 2)]);
        var panel = CreatePanel();
        Amount(panel).SliderValue = 50;
        EnterName("WEB");

        panel.SavePresetCommand.Execute(null);

        Assert.Equal(new[] { "「Web」というプリセットは既にあります。上書きしますか？" }, _dialogs.Confirmations);
        Assert.Equal(new[] { "a", "WEB", "b" }, _presets.Select(p => p.Name)); // 並びの位置は変えない
        Assert.Equal(50, _presets[1].Values!.Get<int>(FakeFilter.AmountKey));
        Assert.Same(_presets[1], panel.SelectedPreset);
        Assert.Equal(1, _presetsChangedCount);
    }

    [Fact]
    public void SavePreset_SameName_No_SavesNothing()
    {
        _presets.Add(Preset("Web", 200));
        var panel = CreatePanel();
        Amount(panel).SliderValue = 50;
        EnterName("Web");
        _dialogs.ConfirmAnswer = false;

        panel.SavePresetCommand.Execute(null);

        Assert.Single(_dialogs.Confirmations);
        Assert.Equal(200, Assert.Single(_presets).Values!.Get<int>(FakeFilter.AmountKey));
        Assert.Equal(0, _presetsChangedCount);
        Assert.Null(panel.SelectedPreset);
    }

    [Fact]
    public void SavePreset_SameNameInOtherFilter_AddsNew()
    {
        // 名前が重ならないのは、同じフィルターの中だけ
        _presets.Add(Preset("Web", 10, "other"));
        var panel = CreatePanel();
        EnterName("Web");

        panel.SavePresetCommand.Execute(null);

        Assert.Empty(_dialogs.Confirmations);
        Assert.Equal(new[] { "other", "fake" }, _presets.Select(p => p.FilterId));
    }

    [Fact]
    public void SavePreset_At100_NewNameShowsM39_ButOverwriteIsAllowed()
    {
        // 100 件は、フィルターのプリセット全体で数える（ほかのフィルターのものも）
        _presets.AddRange(Enumerable.Range(1, PresetName.MaxCount).Select(i => Preset($"p{i}", i, i % 2 == 0 ? "fake" : "other")));
        var panel = CreatePanel();
        EnterName("新しい名前");

        panel.SavePresetCommand.Execute(null);

        Assert.Equal(new[] { "プリセットは 100 件まで保存できます。使わないプリセットを削除してから保存してください。" }, _dialogs.Warnings);
        Assert.Equal(PresetName.MaxCount, _presets.Count);
        Assert.Equal(0, _presetsChangedCount);

        EnterName("p2");
        panel.SavePresetCommand.Execute(null);
        Assert.Equal(PresetName.MaxCount, _presets.Count);
        Assert.Equal(1, _presetsChangedCount);
    }

    // ---------------------------------------------------------------- 削除・読み直し

    [Fact]
    public void DeletePreset_ConfirmsWithM35_RemovesIt_AndKeepsValues()
    {
        _presets.AddRange([Preset("強め", 200), Preset("弱め", 30)]);
        var panel = CreatePanel();
        panel.SelectedPreset = panel.Presets[0];

        panel.DeletePresetCommand.Execute(null);

        Assert.Equal(new[] { "プリセット「強め」を削除しますか？" }, _dialogs.Confirmations);
        Assert.Equal(new[] { "弱め" }, _presets.Select(p => p.Name));
        Assert.Equal(new[] { "弱め" }, panel.Presets.Select(p => p.Name));
        Assert.Null(panel.SelectedPreset);
        Assert.Equal(200L, Amount(panel).Value); // 今の値は変えない
        Assert.Equal(1, _presetsChangedCount);
    }

    [Fact]
    public void DeletePreset_No_KeepsIt()
    {
        _presets.Add(Preset("強め", 200));
        var panel = CreatePanel();
        panel.SelectedPreset = panel.Presets[0];
        _dialogs.ConfirmAnswer = false;

        panel.DeletePresetCommand.Execute(null);

        Assert.Single(_presets);
        Assert.Same(panel.Presets[0], panel.SelectedPreset);
        Assert.Equal(0, _presetsChangedCount);
    }

    [Fact]
    public void RefreshPresets_ReadsNewList_AndClearsMissingSelection()
    {
        // 設定を既定値に戻すと、設定のリストが別のものになる → 読み直すと空になる（値は変えない）
        _presets.Add(Preset("強め", 200));
        var panel = CreatePanel();
        panel.SelectedPreset = panel.Presets[0];

        _presets = new List<FilterPresetData>();
        panel.RefreshPresets();

        Assert.Empty(panel.Presets);
        Assert.Null(panel.SelectedPreset);
        Assert.Equal(200L, Amount(panel).Value);

        EnterName("新しいリスト");
        panel.SavePresetCommand.Execute(null);
        Assert.Single(_presets); // 保存は、新しいリストに書く
    }

    [Fact]
    public void WithoutDialogs_CannotSaveOrDelete()
    {
        // 今までどおりダイアログを渡さずに作ると、プリセットは保存・削除できない（選ぶことはできる）
        _presets.Add(Preset("強め", 200));
        var panel = new FilterPanelViewModel(_filters, new AppLog(LogFile), presets: () => _presets);

        panel.SelectedPreset = panel.Presets[0];

        Assert.Equal(200L, Amount(panel).Value);
        Assert.False(panel.SavePresetCommand.CanExecute(null));
        Assert.False(panel.DeletePresetCommand.CanExecute(null));
    }
}
