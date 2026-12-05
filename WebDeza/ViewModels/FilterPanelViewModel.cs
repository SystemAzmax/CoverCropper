using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Parameters;
using WebDeza.Models;
using WebDeza.Resources;
using WebDeza.Services;

namespace WebDeza.ViewModels;

/// <summary>
/// 編集パネルの「フィルター」（設計書 F-06・5.6）。フィルターの一覧と選んでいるフィルター、パラメーターの入力欄、
/// 対象の表示、プレビュー、［適用］［リセット］を持つ。対象は、アクティブな画像の選択範囲（無ければ画像全体）。
/// </summary>
/// <remarks>
/// プレビュー（設計書 5.8）: 値が既定値（IsIdentity）でない間、表示用画像（フィルター前）の対象の範囲にフィルターをかけ、
/// DocumentViewModel.SetPreview で表示する。画像も履歴も変えない。計算はバックグラウンドで 1 つずつ行い、
/// 計算中に値や選択範囲が変わったら、前の計算の始まりから PreviewInterval 以上空けて、最後の値でやり直す
/// （スライダーの操作中は間引かれ、止まったら必ず最後の値になる）。
/// プレビューをやめるのは、［リセット］・ほかのフィルターを選ぶ・ほかの画像に切り替える・その画像を編集する
/// （確定・元に戻す・やり直し）で、どれも値を既定値に戻す。
/// ［適用］は、フル解像度の画像に RegionFilter でかけて履歴に 1 段積む（ApplyEditAsync）。確定して画像が変わると、
/// 上と同じくプレビューをやめて値を既定値に戻す。
/// 既定値で画像が変わるフィルター（既定値で IsIdentity が false のもの。レンガ模様）は、選んだらすぐに既定値でプレビューする。
/// 画像が変わった（確定・元に戻す・やり直し）後と、ほかの画像に切り替えた後は、値を 1 つ変えるか、選び直すまで休む
/// （プレビューを出さず、［適用］も無効。IsResting）。適用した直後に、新しい画像にかけたプレビューが出て、
/// 二重にかかったように見えるのを防ぐため（設計書 F-06）。ほかのフィルターは、既定値で何もしないので、休みは見た目に表れない。
/// フィルターのプリセット（設計書 F-17）: 選んでいるフィルターのプリセットを選ぶと、値がその値になり、プレビューが出る。
/// 値を変える・［リセット］・［適用］（値が既定値に戻る）・ほかのフィルターや画像に切り替えると、選択欄は空になる。
/// UI のスレッドだけから使う。
/// </remarks>
public sealed partial class FilterPanelViewModel : ObservableObject
{
    /// <summary>プレビューを更新する間隔（設計書 F-06）</summary>
    public static readonly TimeSpan DefaultPreviewInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// 画像に編集を確定させる入り口（DocumentViewModel.ApplyEditAsync と同じ引数）。
    /// MainViewModel は、確定中かを確かめ、ステータスバーの知らせを消してから確定させるものを渡す
    /// </summary>
    public delegate Task EditApplier(DocumentViewModel document, string name, Func<ImageBuffer, CancellationToken, ImageBuffer> edit,
        PixelRect? changedRegion, PixelRect? newSelection, bool resetView);

    private readonly AppLog _log;
    private readonly TimeSpan _previewInterval;
    private readonly EditApplier _applyEdit;
    private readonly IDialogService? _dialogs;
    private readonly Func<IList<FilterPresetData>> _allPresets;
    private readonly Action? _presetsChanged;

    private IImageFilter? _selectedFilter;
    private IReadOnlyList<ParameterViewModel> _parameters = [];
    private DocumentViewModel? _document;

    /// <summary>値をまとめて変えている間（既定値に戻すとき）は、値ごとにプレビューを頼まない</summary>
    private bool _changingValues;

    /// <summary>休んでいるか（IsResting）</summary>
    private bool _resting;

    // プレビューの計算
    private volatile bool _previewRequested;
    private int _previewEpoch;
    private CancellationTokenSource _previewCancellation = new();
    private Task _previewTask = Task.CompletedTask;

    /// <param name="filters">登録されたフィルター（パラメーターのあるものを登録順に並べ、最初のものを選んでおく）</param>
    /// <param name="log">プレビューの計算に失敗したときに書くログ</param>
    /// <param name="previewInterval">プレビューを更新する間隔（null なら DefaultPreviewInterval）</param>
    /// <param name="applyEdit">［適用］で編集を確定させる入り口（null なら DocumentViewModel.ApplyEditAsync を直に呼ぶ）</param>
    /// <param name="dialogs">プリセットの名前の入力と確かめに使う（null ならプリセットを保存・削除できない）</param>
    /// <param name="presets">
    /// 設定のフィルターのプリセットのすべて（登録されていないフィルターのものも）を返す。保存・削除はこれを書き換える。
    /// 設定を既定値に戻すと別のリストになるので、使うたびに呼ぶ（null ならこのパネルだけのリスト）
    /// </param>
    /// <param name="presetsChanged">プリセットを保存・削除したときに呼ぶ（設定ファイルに書く）</param>
    public FilterPanelViewModel(FilterRegistry filters, AppLog log, TimeSpan? previewInterval = null, EditApplier? applyEdit = null,
        IDialogService? dialogs = null, Func<IList<FilterPresetData>>? presets = null, Action? presetsChanged = null)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(log);
        _log = log;
        _previewInterval = previewInterval ?? DefaultPreviewInterval;
        _applyEdit = applyEdit ?? ((document, name, edit, changedRegion, newSelection, resetView)
            => document.ApplyEditAsync(name, edit, changedRegion, newSelection, resetView));
        _dialogs = dialogs;
        var ownPresets = new List<FilterPresetData>();
        _allPresets = presets ?? (() => ownPresets);
        _presetsChanged = presetsChanged;
        Filters = filters.All.Where(f => f.Parameters.Count > 0).ToList();
        SelectedFilter = Filters.FirstOrDefault();
    }

    /// <summary>
    /// 選択欄のフィルターの一覧（パラメーターのあるものだけ。登録順）。
    /// パラメーターの無いフィルターは、メニューからすぐにかけるので並べない（設計書 F-06）
    /// </summary>
    public IReadOnlyList<IImageFilter> Filters { get; }

    /// <summary>選んでいるフィルター。変えると、入力欄がそのフィルターのもの（既定値）になり、プレビューをやめる</summary>
    public IImageFilter? SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedFilter) || !Filters.Contains(value)) return;
            EndPreview();
            foreach (var parameter in _parameters) parameter.ValueChanged -= OnParameterValueChanged;
            _selectedFilter = value;
            _resting = false; // 選んだら休まない（既定値で画像が変わるフィルターは、すぐにプレビューする）
            _parameters = ParameterViewModel.CreateAll(value.Parameters);
            foreach (var parameter in _parameters) parameter.ValueChanged += OnParameterValueChanged;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Parameters));
            ClearSelectedPreset();
            RefreshPresets();
            SavePresetCommand.NotifyCanExecuteChanged();
            OnValuesChanged();
        }
    }

    /// <summary>
    /// メニューでフィルターを選ぶ: 選んでいるものと違えば選び替え、同じなら休みをやめる（既定値で画像が変わるフィルターは、
    /// 適用した後に休んでいても、メニューで選び直すとプレビューが出る。設計書 F-06）
    /// </summary>
    public void Choose(IImageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (!ReferenceEquals(filter, _selectedFilter))
        {
            SelectedFilter = filter;
            return;
        }
        if (!_resting) return;
        _resting = false;
        OnValuesChanged();
    }

    /// <summary>選んでいるフィルターのパラメーターの入力欄（画面は ParameterTemplates.xaml が作る）</summary>
    public IReadOnlyList<ParameterViewModel> Parameters => _parameters;

    /// <summary>今の値</summary>
    public ParameterValues Values => ParameterViewModel.ToValues(_parameters);

    /// <summary>編集パネルの「フィルター」を開いているか（メニュー［フィルター］で選んだら開く）</summary>
    [ObservableProperty]
    private bool _isExpanded = true;

    /// <summary>値がすべて既定値で、画像を変えないか（プレビューをしない）</summary>
    public bool IsIdentity => _selectedFilter is null || _selectedFilter.IsIdentity(Values.Normalize(_selectedFilter.Parameters));

    /// <summary>
    /// 休んでいるか: 画像が変わった後・ほかの画像に切り替えた後で、値を変えるか選び直すまで、プレビューを出さず［適用］も無効にする。
    /// 既定値で画像が変わるフィルターのため（ほかのフィルターは、このとき値が既定値なので、休んでいなくても何もしない）
    /// </summary>
    public bool IsResting => _resting;

    /// <summary>今の値でプレビューし、［適用］できるか（画像を変える値で、休んでいない）</summary>
    private bool HasEffect => !IsIdentity && !_resting;

    /// <summary>
    /// 対象の画像（MainViewModel が、アクティブな画像に合わせて入れる）。
    /// 変えると、前の画像のプレビューをやめ、値を既定値に戻す
    /// </summary>
    public DocumentViewModel? Document
    {
        get => _document;
        set
        {
            if (ReferenceEquals(value, _document)) return;
            EndPreview();
            if (_document is not null) _document.PropertyChanged -= OnDocumentPropertyChanged;
            _document = value;
            if (_document is not null) _document.PropertyChanged += OnDocumentPropertyChanged;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TargetText));
            ApplyCommand.NotifyCanExecuteChanged();
            ResetValues(rest: true);
        }
    }

    /// <summary>対象の表示: 選択範囲があれば「対象: 選択範囲」、無ければ「対象: 画像全体」（画像が無ければ空）</summary>
    public string TargetText => _document is null ? "" : _document.Selection is null ? Strings.Panel_Filter_TargetImage : Strings.Panel_Filter_TargetSelection;

    /// <summary>
    /// プレビューの計算（頼まれた分が終わると完了する。何もしていなければ完了済み）。テストで、プレビューが出るのを待つのに使う
    /// </summary>
    public Task PreviewTask => _previewTask;

    private bool CanApply() => _document is { IsBusy: false } && HasEffect;

    /// <summary>
    /// ［適用］（設計書 F-06）: フル解像度の画像の対象（選択範囲。無ければ画像全体）にフィルターをかけ、履歴に 1 段積む。
    /// 選択範囲にかけたときは、履歴はその範囲の画素だけを持つ。選択範囲はそのまま。値が既定値のときは無効。
    /// 確定して画像が変わると、値は既定値に戻る（失敗したときは、値もプレビューもそのまま）
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync()
    {
        if (!CanApply() || _selectedFilter is not { } filter) return Task.CompletedTask;
        var document = _document!;
        var values = Values;
        var selection = document.Selection;
        return _applyEdit(document, filter.DisplayName,
            (image, token) => RegionFilter.Apply(image, selection, filter, values, FilterContext.ForExport(token)),
            changedRegion: selection, newSelection: selection, resetView: false);
    }

    private bool CanReset() => _parameters.Any(p => !p.IsDefault);

    /// <summary>
    /// ［リセット］: すべての値を既定値に戻す（プレビューも消える。既定値で画像が変わるフィルターは、既定値でプレビューし直す）
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReset))]
    private void Reset() => ResetValues(rest: false);

    /// <summary>すべての値を既定値に戻す（プリセットの選択欄も空にする）。rest なら、値を変えるか選び直すまで休む</summary>
    private void ResetValues(bool rest)
    {
        ClearSelectedPreset();
        _resting = rest;
        _changingValues = true;
        try
        {
            foreach (var parameter in _parameters) parameter.ResetToDefault();
        }
        finally
        {
            _changingValues = false;
        }
        OnValuesChanged();
    }

    private void OnParameterValueChanged(object? sender, EventArgs e)
    {
        if (_changingValues) return;
        _resting = false; // 値を変えたら休みをやめる
        ClearSelectedPreset(); // どのプリセットとも違う印
        OnValuesChanged();
    }

    private void OnValuesChanged()
    {
        OnPropertyChanged(nameof(Values));
        OnPropertyChanged(nameof(IsIdentity));
        OnPropertyChanged(nameof(IsResting));
        ResetCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();
        RequestPreview();
    }

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentViewModel.Selection):
                // 選択範囲を変えたら、新しい範囲でプレビューし直す
                OnPropertyChanged(nameof(TargetText));
                RequestPreview();
                break;
            case nameof(DocumentViewModel.Image):
                // その画像を編集した（確定・元に戻す・やり直し）ら、プレビューをやめて休む
                EndPreview();
                ResetValues(rest: true);
                break;
            case nameof(DocumentViewModel.IsBusy):
                ApplyCommand.NotifyCanExecuteChanged();
                break;
        }
    }

    // ---------------------------------------------------------------- フィルターのプリセット（設計書 F-17）

    private IReadOnlyList<FilterPresetData> _presets = [];
    private FilterPresetData? _selectedPreset;

    /// <summary>選択欄に出すプリセット: 選んでいるフィルターのものだけ（保存した順）</summary>
    public IReadOnlyList<FilterPresetData> Presets => _presets;

    /// <summary>
    /// 選んでいるプリセット。選ぶと、パラメーターの値がその値になり、プレビューが出る（休みもやめる）。値を変えると null（選択欄は空）になる
    /// </summary>
    public FilterPresetData? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedPreset) || !_presets.Contains(value) || _selectedFilter is not { } filter) return;
            var values = (value.Values ?? ParameterValues.Empty).Normalize(filter.Parameters);
            _changingValues = true;
            try
            {
                foreach (var parameter in _parameters) parameter.SetValue(values[parameter.Key]);
            }
            finally
            {
                _changingValues = false;
            }
            _resting = false;
            SetSelectedPreset(value);
            OnValuesChanged();
        }
    }

    private void SetSelectedPreset(FilterPresetData? preset)
    {
        if (ReferenceEquals(preset, _selectedPreset)) return;
        _selectedPreset = preset;
        OnPropertyChanged(nameof(SelectedPreset));
        DeletePresetCommand.NotifyCanExecuteChanged();
    }

    private void ClearSelectedPreset() => SetSelectedPreset(null);

    /// <summary>
    /// 選択欄のプリセットを、設定から読み直す（設定を既定値に戻した後などに MainViewModel が呼ぶ）。
    /// 選んでいたプリセットが無くなったら、選択欄を空にする（値は変えない）
    /// </summary>
    public void RefreshPresets()
    {
        var id = _selectedFilter?.Id;
        _presets = id is null ? [] : _allPresets().Where(p => string.Equals(p.FilterId, id, StringComparison.Ordinal)).ToList();
        if (_selectedPreset is not null && !_presets.Contains(_selectedPreset)) ClearSelectedPreset();
        OnPropertyChanged(nameof(Presets));
    }

    private bool CanSavePreset() => _dialogs is not null && _selectedFilter is not null;

    /// <summary>
    /// プリセットの［保存…］: 名前を入れて、今の値を選んでいるフィルターのプリセットにする。
    /// 同じフィルターに同じ名前（大文字と小文字は区別しない）があれば M34 で上書きを確かめ、［いいえ］なら保存しない。
    /// フィルターのプリセットが 100 件あるときに新しい名前で保存しようとしたら M39 を出す。保存したら設定に書き、選択欄をそのプリセットにする
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSavePreset))]
    private void SavePreset()
    {
        if (!CanSavePreset() || _selectedFilter is not { } filter) return;
        var input = new NameInputDialogViewModel(Strings.FilterPreset_SaveTitle, Strings.Preset_NameLabel, _selectedPreset?.Name);
        if (!_dialogs!.ShowNameInputDialog(input) || input.AcceptedName is not { } name) return;

        var all = _allPresets();
        int index = IndexOfPreset(all, filter.Id, name);
        if (index >= 0)
        {
            if (!_dialogs.Confirm(Messages.M34_ConfirmOverwritePreset(all[index].Name))) return;
        }
        else if (all.Count >= PresetName.MaxCount)
        {
            _dialogs.ShowWarning(Messages.M39_TooManyPresets(PresetName.MaxCount));
            return;
        }

        var preset = new FilterPresetData { Name = name, FilterId = filter.Id, Values = Values };
        if (index >= 0) all[index] = preset; // 並びの位置は変えない
        else all.Add(preset);
        _presetsChanged?.Invoke();
        _log.Write($"Filter preset saved: {name} ({filter.Id})");

        RefreshPresets();
        SetSelectedPreset(preset); // 値は今のままなので、入れ直さない
    }

    private bool CanDeletePreset() => _dialogs is not null && _selectedPreset is not null;

    /// <summary>プリセットの［削除］: 選んでいるプリセットを、M35 で確かめてから消す（今の値は変えない）。消したら設定に書く</summary>
    [RelayCommand(CanExecute = nameof(CanDeletePreset))]
    private void DeletePreset()
    {
        if (!CanDeletePreset() || _selectedPreset is not { } preset) return;
        if (!_dialogs!.Confirm(Messages.M35_ConfirmDeletePreset(preset.Name))) return;

        _allPresets().Remove(preset);
        _presetsChanged?.Invoke();
        _log.Write($"Filter preset deleted: {preset.Name} ({preset.FilterId})");
        ClearSelectedPreset();
        RefreshPresets();
    }

    /// <summary>同じフィルターで同じ名前のプリセットの位置。無ければ -1</summary>
    private static int IndexOfPreset(IList<FilterPresetData> presets, string filterId, string name)
    {
        for (int i = 0; i < presets.Count; i++)
        {
            if (string.Equals(presets[i].FilterId, filterId, StringComparison.Ordinal) && PresetName.Comparer.Equals(presets[i].Name, name))
                return i;
        }
        return -1;
    }

    // ---------------------------------------------------------------- プレビュー（設計書 5.8）

    /// <summary>今の値と選択範囲でのプレビューを頼む。既定値（か、休んでいる）なら、プレビューをやめる</summary>
    private void RequestPreview()
    {
        if (_document is null || _selectedFilter is null || !HasEffect)
        {
            EndPreview();
            return;
        }

        _previewRequested = true;
        if (_previewTask.IsCompleted) _previewTask = RunPreviewsAsync();
    }

    /// <summary>プレビューをやめる: 頼んである分と計算中の分を捨て、今の画像の表示に戻す</summary>
    private void EndPreview()
    {
        _previewRequested = false;
        _previewEpoch++;
        if (!_previewTask.IsCompleted)
        {
            // 計算中のものを止める（結果は、番号が変わったので捨てられる）
            _previewCancellation.Cancel();
            _previewCancellation = new CancellationTokenSource();
        }
        _document?.SetPreview(null);
    }

    /// <summary>頼まれている間、プレビューを 1 つずつ計算して表示する</summary>
    private async Task RunPreviewsAsync()
    {
        while (_previewRequested)
        {
            _previewRequested = false;
            if (_document is not { } document || _selectedFilter is not { } filter) return;

            var baseDisplay = document.BaseDisplay;
            var selection = document.Selection;
            var values = Values;
            int epoch = _previewEpoch;
            var token = _previewCancellation.Token;
            long started = Stopwatch.GetTimestamp();

            DisplayImage? preview = null;
            try
            {
                preview = await Task.Run(() => RenderPreview(baseDisplay, selection, filter, values, token));
            }
            catch (OperationCanceledException)
            {
                // プレビューをやめた
            }
            catch (Exception ex)
            {
                // フィルターの例外でアプリを落とさない。表示は変えずに、ログに書く（設計書 5.10-6）
                _log.Error($"Preview failed: {filter.Id} ({document.Path})", ex);
            }

            // 古い計算の結果は捨てる（やめた後・ほかの画像に切り替えた後・画像が変わった後のもの）
            if (preview is not null && epoch == _previewEpoch && ReferenceEquals(_document, document)
                && ReferenceEquals(document.BaseDisplay, baseDisplay))
            {
                document.SetPreview(preview);
            }

            if (_previewRequested)
            {
                var wait = _previewInterval - Stopwatch.GetElapsedTime(started);
                if (wait > TimeSpan.Zero) await Task.Delay(wait);
            }
        }
    }

    /// <summary>
    /// 表示用画像（フィルター前）の、選択範囲に当たる範囲にフィルターをかけたものを作る（バックグラウンドで呼ぶ）。
    /// 選択範囲は表示用画像の座標に換算し、長さを持つパラメーターは PixelScale で換算させる（見た目を確定後とそろえるため）
    /// </summary>
    public static DisplayImage RenderPreview(DisplayImage baseDisplay, PixelRect? selection, IImageFilter filter,
        ParameterValues values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseDisplay);
        PixelRect? region = selection is { } rect ? baseDisplay.ToDisplayRect(rect) : null;
        var image = RegionFilter.Apply(baseDisplay.Image, region, filter, values,
            new FilterContext(baseDisplay.PixelScale, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        return baseDisplay.WithImage(image);
    }
}
