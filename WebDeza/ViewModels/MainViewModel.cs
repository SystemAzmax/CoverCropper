using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Editing;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Geometry;
using WebDeza.Imaging.Operations;
using WebDeza.Imaging.Parameters;
using WebDeza.Models;
using WebDeza.Resources;
using WebDeza.Services;
using WebDeza.Views.Canvas;

namespace WebDeza.ViewModels;

/// <summary>
/// メインウィンドウの ViewModel（設計書 5.6）。開いている画像の一覧（Documents）とアクティブな画像を持つ。
/// </summary>
/// <remarks>
/// 開いた画像は Documents に足していき、画像ごとに子ウィンドウが 1 つできる（設計書 F-01・F-02）。
/// </remarks>
public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>同時に開ける画像の数（設計書 F-01）</summary>
    public const int MaxDocuments = 50;

    private readonly FormatRegistry _formats;
    private readonly SettingsService _settingsService;
    private readonly IDialogService _dialogs;
    private readonly AppLog _log;
    private readonly FileCollector _collector;
    private readonly ExportService _exporter;
    private readonly TimeProvider _time;

    /// <param name="tools">登録された道具（null なら道具なし。テストで省くため）</param>
    /// <param name="filters">登録されたフィルター（null ならフィルターなし。テストで省くため）</param>
    /// <param name="exporter">保存の処理（null なら formats で作る。テストで日時やファイル名の決め方を差し替えるため）</param>
    /// <param name="time">今の日時（設定の書き出しのファイル名に使う。null ならシステムの時計）</param>
    public MainViewModel(FormatRegistry formats, SettingsService settingsService, IDialogService dialogs, AppLog log,
        ToolRegistry? tools = null, FilterRegistry? filters = null, ExportService? exporter = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(formats);
        ArgumentNullException.ThrowIfNull(settingsService);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(log);
        _formats = formats;
        _settingsService = settingsService;
        _dialogs = dialogs;
        _log = log;
        _collector = new FileCollector(formats);
        _exporter = exporter ?? new ExportService(formats);
        _time = time ?? TimeProvider.System;
        filters ??= new FilterRegistry();
        Filters = filters.All.ToList();

        var loaded = settingsService.Load();
        Settings = loaded.Settings;
        // フィルターのプリセットは設定のリストを直に書き換える（既定値に戻すと別のリストになるので、使うたびに設定から取る）
        FilterPanel = new FilterPanelViewModel(filters, log, applyEdit: ApplyEditAsync, dialogs: dialogs,
            presets: () => Settings.FilterPresets, presetsChanged: SaveSettingsQuietly);
        if (loaded.Messages.Count > 0)
        {
            StatusMessage = string.Join(Strings.Status_Separator, loaded.Messages);
            _log.Write($"Settings: {string.Join(" / ", loaded.Messages)} ({settingsService.FilePath})");
        }

        Documents.CollectionChanged += OnDocumentsChanged;

        // 選択範囲の比率は、保存してある設定から選択欄の状態を作る（設計書 F-04）
        AspectOptions = AspectOptionViewModel.CreateAll();
        _selectedAspect = AspectOptions[0];
        LoadSelectionAspect(Settings.SelectionAspect);

        // 道具のボタンは登録内容から作り、最初に登録した道具を既定にする（設計書 F-03）
        ToolItems = (tools?.All ?? []).Select(t => new ToolItemViewModel(t)).ToList();
        CurrentTool = ToolItems.FirstOrDefault()?.Factory;

        // 表示の言語は、起動の最初に App が決めて表示言語に入れてある（設計書 F-16）。
        // チェックは次の起動で使う言語に付ける（設定で選んだ言語。選んでいなければ、今の画面と同じ Windows の表示言語の言語）
        RunningLanguage = DisplayLanguage.FromCulture(CultureInfo.CurrentUICulture);
        _selectedLanguage = Settings.Language ?? RunningLanguage;

        // 画面のテーマは、設定で選んだもの（選んでいなければダーク）。起動したときに App がこれを当てる（設計書 F-12）
        _selectedTheme = DisplayTheme.Resolve(Settings.Theme);
    }

    /// <summary>検証済みの設定（変えたら SaveSettingsQuietly で保存する）</summary>
    public AppSettings Settings { get; }

    /// <summary>開いている画像（開いた順）</summary>
    public ObservableCollection<DocumentViewModel> Documents { get; } = new();

    /// <summary>アクティブな画像（メニュー・道具・編集パネル・ステータスバーの対象）。画像が無ければ null</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage), nameof(WindowTitle), nameof(StatusText), nameof(IsEditPanelEnabled),
        nameof(UndoHeader), nameof(RedoHeader), nameof(UndoToolTip), nameof(RedoToolTip),
        nameof(IsZoomEnabled), nameof(ZoomText), nameof(ZoomSliderPosition), nameof(ZoomSliderTicks))]
    [NotifyCanExecuteChangedFor(nameof(CloseCommand), nameof(ZoomInCommand), nameof(ZoomOutCommand),
        nameof(ZoomToFitCommand), nameof(ZoomToActualSizeCommand), nameof(ZoomToPercentCommand), nameof(ShowZoomInputCommand),
        nameof(SelectToolCommand),
        nameof(SelectAllCommand), nameof(DeselectCommand), nameof(UseSelectToolCommand), nameof(CropCommand),
        nameof(UndoCommand), nameof(RedoCommand), nameof(RotateRightCommand), nameof(RotateLeftCommand),
        nameof(FlipHorizontalCommand), nameof(FlipVerticalCommand), nameof(ResizeImageCommand), nameof(SelectFilterCommand),
        nameof(ApplyFilterCommand), nameof(ExportCommand))]
    private DocumentViewModel? _activeDocument;

    /// <summary>読み込み中・編集の確定中（このあいだは開くなどを無効にし、カーソルを待機にする）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditPanelEnabled), nameof(IsZoomEnabled))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(CloseCommand), nameof(ExitCommand),
        nameof(ZoomInCommand), nameof(ZoomOutCommand), nameof(ZoomToFitCommand), nameof(ZoomToActualSizeCommand), nameof(ZoomToPercentCommand),
        nameof(ShowZoomInputCommand),
        nameof(SelectToolCommand), nameof(SelectAllCommand), nameof(DeselectCommand), nameof(UseSelectToolCommand),
        nameof(CropCommand), nameof(UndoCommand), nameof(RedoCommand), nameof(RotateRightCommand), nameof(RotateLeftCommand),
        nameof(FlipHorizontalCommand), nameof(FlipVerticalCommand), nameof(ResizeImageCommand), nameof(SelectFilterCommand),
        nameof(ApplyFilterCommand), nameof(ExportCommand), nameof(ResetSettingsCommand),
        nameof(ExportSettingsCommand), nameof(ImportSettingsCommand))]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value) => NotifyDocumentCommandsChanged();

    /// <summary>読み込み中か（IsBusy の元の 1 つ。もう 1 つは、どれかの画像の編集の確定中）</summary>
    private bool _isLoading;

    /// <summary>IsBusy を、読み込み中か、どれかの画像が編集の確定中かに合わせる</summary>
    private void UpdateIsBusy() => IsBusy = _isLoading || Documents.Any(d => d.IsBusy);

    /// <summary>
    /// 画像を足した・閉じたとき: 画像ごとの編集の確定中を見張る（編集の確定は DocumentViewModel が行うので、
    /// その間アプリ全体を確定中にするため）。閉じた画像からは外す
    /// </summary>
    private void OnDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (DocumentViewModel document in e.OldItems) document.PropertyChanged -= OnDocumentPropertyChanged;
        if (e.NewItems is not null)
            foreach (DocumentViewModel document in e.NewItems) document.PropertyChanged += OnDocumentPropertyChanged;
        NotifyDocumentCommandsChanged();
    }

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentViewModel.IsBusy)) UpdateIsBusy();
    }

    /// <summary>開いている画像の数で有効・無効が決まるコマンドに、変わったことを知らせる</summary>
    private void NotifyDocumentCommandsChanged()
    {
        ExportAllCommand.NotifyCanExecuteChanged();
        NextDocumentCommand.NotifyCanExecuteChanged();
        PreviousDocumentCommand.NotifyCanExecuteChanged();
        ActivateDocumentCommand.NotifyCanExecuteChanged();
        CloseAllCommand.NotifyCanExecuteChanged();
        CascadeWindowsCommand.NotifyCanExecuteChanged();
        TileWindowsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>ステータスバーの末尾に出すメッセージ</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private string? _statusMessage;

    public bool HasImage => ActiveDocument is not null;

    /// <summary>編集パネルを操作できるか（画像があり、読み込み中・編集の確定中でない。設計書 4.2）</summary>
    public bool IsEditPanelEnabled => !IsBusy && ActiveDocument is not null;

    /// <summary>編集パネルの「選択範囲」の入力欄（アクティブな画像の選択範囲）</summary>
    public SelectionPanelViewModel SelectionPanel { get; } = new();

    /// <summary>編集パネルの「フィルター」（アクティブな画像が対象。設計書 F-06）</summary>
    public FilterPanelViewModel FilterPanel { get; }

    /// <summary>
    /// ウィンドウのタイトル: 「{アクティブな画像のファイル名} - webDeza」（画像が無いときは「webDeza」）。
    /// アプリ名は表示言語に合ったもの（StoreReleaseKit の 3.9。データの保存先は AppInfo.ProductName のまま）
    /// </summary>
    public string WindowTitle => ActiveDocument is { } document
        ? $"{document.FileName} - {AppInfoProvider.GetProductName()}"
        : AppInfoProvider.GetProductName();

    /// <summary>
    /// ステータスバーの文字（設計書 4.2）: 「画像: {幅}×{高さ} ／ 選択範囲: ({X}, {Y}) {幅}×{高さ} ／ {メッセージ}」。
    /// 選択範囲が無いときは、その項目を出さない。倍率は、ステータスバーの右の入力欄に出す（ZoomText。実装計画書 23-2）
    /// </summary>
    public string StatusText
    {
        get
        {
            var parts = new List<string>();
            if (ActiveDocument is { } document)
            {
                parts.Add(Messages.Format(Strings.Status_Image, document.ImageWidth, document.ImageHeight));
                if (document.Selection is { } s) parts.Add(Messages.Format(Strings.Status_Selection, s.X, s.Y, s.Width, s.Height));
            }
            if (!string.IsNullOrEmpty(StatusMessage)) parts.Add(StatusMessage);
            return string.Join(Strings.Status_Separator, parts);
        }
    }

    partial void OnActiveDocumentChanged(DocumentViewModel? oldValue, DocumentViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnActiveDocumentPropertyChanged;
            oldValue.IsActive = false;
        }
        if (newValue is not null)
        {
            newValue.PropertyChanged += OnActiveDocumentPropertyChanged;
            newValue.IsActive = true;
        }
        SelectionPanel.Document = newValue;
        FilterPanel.Document = newValue; // 前の画像のプレビューは消える
    }

    private void OnActiveDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 選択範囲・画像が変わったら、ステータスバーを更新する（子ウィンドウの位置やアクティブの印が変わっただけのときは要らない）
        if (e.PropertyName is nameof(DocumentViewModel.WindowBounds) or nameof(DocumentViewModel.IsActive)) return;
        // 倍率と範囲（キャンバスが書く）は、ステータスバーの右の倍率の操作だけを更新する
        if (e.PropertyName is nameof(DocumentViewModel.ZoomPercent) or nameof(DocumentViewModel.MinZoomPercent)
            or nameof(DocumentViewModel.MaxZoomPercent))
        {
            NotifyZoomChanged();
            return;
        }
        if (e.PropertyName == nameof(DocumentViewModel.Selection))
        {
            DeselectCommand.NotifyCanExecuteChanged();
            CropCommand.NotifyCanExecuteChanged();
        }
        else if (e.PropertyName is nameof(DocumentViewModel.UndoName) or nameof(DocumentViewModel.RedoName))
        {
            NotifyHistoryChanged();
        }
        OnPropertyChanged(nameof(StatusText));
    }

    /// <summary>選択範囲の比率（全画像共通の設定）を、画像の大きさに当てはめたもの</summary>
    private AspectRatio? SelectionAspect(int imageWidth, int imageHeight)
        => Settings.SelectionAspect.ToAspectRatio(imageWidth, imageHeight);

    // ---------------------------------------------------------------- 開く

    private bool CanOpen => !IsBusy;

    /// <summary>［開く］ / Ctrl+O（複数を選べる）。選んだフォルダを、次に「開く」で最初に出すフォルダとして覚える</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync()
    {
        var paths = _dialogs.ShowOpenImageDialog(Settings.LastOpenFolder, OpenFileFilter.Build(_formats));
        if (paths is not { Count: > 0 }) return;

        Settings.LastOpenFolder = Path.GetDirectoryName(Path.GetFullPath(paths[0]));
        SaveSettingsQuietly();
        await OpenPathsAsync(paths);
    }

    /// <summary>
    /// ドラッグ＆ドロップで受け入れるか（設計書 F-01）: 対応ファイルかフォルダを 1 つでも含む。読み込み中は受け入れない（設計書 4.2）。
    /// 受け入れたら、落とされたパスを OpenPathsAsync に渡す
    /// </summary>
    public bool CanAcceptDrop(IReadOnlyList<string>? paths)
        => !IsBusy && paths is { Count: > 0 } && _collector.ContainsOpenable(paths);

    /// <summary>画像を 1 枚開く（OpenPathsAsync の 1 件の場合）</summary>
    public Task LoadAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return OpenPathsAsync([path]);
    }

    /// <summary>
    /// 画像を開く（設計書 F-01）。「開く」・D&amp;D・コマンドライン引数の共通の入り口で、ファイルとフォルダを受け取る。
    /// 開くファイルは FileCollector で決め（フォルダ直下の対応ファイル・重複は 1 つ・フルパスの自然順・上限まで）、
    /// その順に 1 枚ずつ、読み込みと表示用画像の作成をバックグラウンドで行い、Documents に足していく。
    /// 終わったら、今回の中で（自然順の）最後の画像をアクティブにする。既に開いている画像は開き直さず、選ぶだけにする。
    /// </summary>
    /// <remarks>
    /// 知らせ方:
    /// <list type="bullet">
    /// <item>新しく開いた（または非対応を除いた）ときは、ステータスバーに M09（「{n} 件を開きました。」。除いたものがあれば件数を続ける）</item>
    /// <item>同時に開ける数を超えた分は開かず、ステータスバーに M15</item>
    /// <item>開くものが無いとき: 指定したファイルが非対応なら M01、フォルダに対応する画像が無ければステータスバーに M14</item>
    /// <item>読めなかったものは開かない。読もうとしたのが 1 件なら M01（要るものがあれば M21 を続ける）/ M02、
    /// 2 件以上なら、読めなかったものを M29 でまとめて 1 回で知らせる</item>
    /// </list>
    /// </remarks>
    public async Task OpenPathsAsync(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (IsBusy || paths.Count == 0) return;

        var failures = new List<(string FileName, string Reason)>();
        var opened = new List<DocumentViewModel>();
        CollectResult collected;

        StatusMessage = null;
        _isLoading = true;
        UpdateIsBusy();
        try
        {
            // フォルダの中を見るので、バックグラウンドで行う（ネットワークのフォルダなどで画面を止めない）
            var openPaths = Documents.Select(d => d.Path).ToList();
            int capacity = MaxDocuments - Documents.Count;
            collected = await Task.Run(() => _collector.Collect(paths, openPaths, capacity));

            foreach (var fullPath in collected.Files)
            {
                var (document, error) = await LoadDocumentAsync(fullPath);
                if (document is not null)
                {
                    Documents.Add(document);
                    opened.Add(document);
                }
                else
                {
                    failures.Add((Path.GetFileName(fullPath), error!));
                }
            }
        }
        finally
        {
            _isLoading = false;
            UpdateIsBusy();
        }

        // 今回の中で（自然順の）最後にあって、開いている画像をアクティブにする
        var select = collected.Files.Concat(collected.AlreadyOpen)
            .Order(NaturalStringComparer.Instance)
            .Select(FindDocument)
            .LastOrDefault(d => d is not null);
        if (select is not null) ActiveDocument = select;

        var messages = new List<string>();
        if (collected.Files.Count == 0 && collected.AlreadyOpen.Count == 0 && collected.OverLimit == 0)
        {
            if (collected.Unsupported > 0) _dialogs.ShowError(Messages.M01_UnsupportedFormat);
            else if (collected.FolderHadNoImages) messages.Add(Messages.M14_FolderHasNoImages);
        }
        else if (opened.Count > 0 || collected.Unsupported > 0)
        {
            messages.Add(Messages.M09_Opened(opened.Count, collected.Unsupported));
        }
        if (collected.OverLimit > 0) messages.Add(Messages.M15_OverLimit(MaxDocuments, collected.OverLimit));
        if (messages.Count > 0) StatusMessage = string.Join(" ", messages);

        if (failures.Count > 0)
        {
            _dialogs.ShowError(collected.Files.Count == 1
                ? failures[0].Reason
                : Messages.M29_OpenFailed(failures.Select(f => (f.FileName, f.Reason.Replace("\n", " "))).ToList()));
        }
    }

    /// <summary>開いている画像を、フルパスで探す（大文字小文字は区別しない）</summary>
    private DocumentViewModel? FindDocument(string fullPath)
        => Documents.FirstOrDefault(d => string.Equals(d.Path, fullPath, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 画像を 1 枚読み込む。読めない形式は M01（要るものがあれば M21 を続ける）、そのほかの失敗は M02 の文を返す。
    /// 例外はアプリを落とさず、ログに書く（設計書 5.10-6）
    /// </summary>
    private async Task<(DocumentViewModel? Document, string? Error)> LoadDocumentAsync(string fullPath)
    {
        if (!_formats.CanDecode(fullPath)) return (null, Messages.M01_UnsupportedFormat);

        try
        {
            var (image, display, size) = await Task.Run(() =>
            {
                var decoded = _formats.Decode(fullPath);
                var display = DisplayImage.Create(decoded.Image);
                return (decoded.Image, display, DocumentViewModel.GetFileSize(fullPath));
            });
            return (new DocumentViewModel(fullPath, image, display, size, SelectionAspect, _dialogs, _log), null);
        }
        catch (UnsupportedImageFormatException ex)
        {
            // 拡張子は対応していても、中身が読めない・OS のコーデック（拡張機能）が無い
            _log.Error($"Load not supported: {fullPath}", ex);
            return (null, ex.Requirement is { } requirement
                ? $"{Messages.M01_UnsupportedFormat}\n{Messages.M21_Requirement(requirement)}"
                : Messages.M01_UnsupportedFormat);
        }
        catch (NotSupportedException ex)
        {
            _log.Error($"Load not supported: {fullPath}", ex);
            return (null, Messages.M01_UnsupportedFormat);
        }
        catch (OutOfMemoryException ex)
        {
            _log.Error($"Load OOM: {fullPath}", ex);
            return (null, Messages.M02_LoadFailed(Messages.OutOfMemory));
        }
        catch (Exception ex)
        {
            // 壊れたファイル・大きすぎる画像・形式プラグインの例外など
            _log.Error($"Load failed: {fullPath}", ex);
            return (null, Messages.M02_LoadFailed(ex.Message));
        }
    }

    // ---------------------------------------------------------------- 切り替え

    private bool CanSwitchDocument => !IsBusy && Documents.Count > 1;

    /// <summary>Ctrl+Tab: 次の画像をアクティブにする（開いた順。最後の次は最初）</summary>
    [RelayCommand(CanExecute = nameof(CanSwitchDocument))]
    private void NextDocument() => SwitchDocument(+1);

    /// <summary>Ctrl+Shift+Tab: 前の画像をアクティブにする（最初の前は最後）</summary>
    [RelayCommand(CanExecute = nameof(CanSwitchDocument))]
    private void PreviousDocument() => SwitchDocument(-1);

    private void SwitchDocument(int step)
    {
        if (Documents.Count == 0) return;
        int index = ActiveDocument is null ? -1 : Documents.IndexOf(ActiveDocument);
        int next = index < 0 ? 0 : ((index + step) % Documents.Count + Documents.Count) % Documents.Count;
        ActiveDocument = Documents[next];
    }

    private bool CanActivateDocument(DocumentViewModel? document) => !IsBusy && document is not null && Documents.Contains(document);

    /// <summary>メニュー［ウィンドウ］の一覧で選んだ画像をアクティブにする</summary>
    [RelayCommand(CanExecute = nameof(CanActivateDocument))]
    private void ActivateDocument(DocumentViewModel? document)
    {
        if (CanActivateDocument(document)) ActiveDocument = document;
    }

    // ---------------------------------------------------------------- 並べ方（メニュー［ウィンドウ］）

    /// <summary>
    /// 子ウィンドウの並べ方を頼まれた（ワークスペースの大きさは画面にしか無いので、メインウィンドウが受けてワークスペースに並べさせる）
    /// </summary>
    public event EventHandler<WindowArrangement>? ArrangeWindowsRequested;

    private bool HasDocumentsAndIdle => !IsBusy && Documents.Count > 0;

    /// <summary>［ウィンドウ］→［重ねて表示］（左上から少しずつずらす。最大化を解く。設計書 F-02）</summary>
    [RelayCommand(CanExecute = nameof(HasDocumentsAndIdle))]
    private void CascadeWindows() => ArrangeWindowsRequested?.Invoke(this, WindowArrangement.Cascade);

    /// <summary>［ウィンドウ］→［並べて表示］（格子に分けて、すべてが見えるようにする。最大化を解く。設計書 F-02）</summary>
    [RelayCommand(CanExecute = nameof(HasDocumentsAndIdle))]
    private void TileWindows() => ArrangeWindowsRequested?.Invoke(this, WindowArrangement.Tile);

    /// <summary>ステータスバーの倍率: 10% 以上は整数、10% 未満は小数 1 桁まで（例: 37%、156%、6.3%）</summary>
    public static string FormatZoomPercent(double percent)
        => (percent >= 10 ? Math.Round(percent, MidpointRounding.AwayFromZero).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                          : percent.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)) + "%";

    // ---------------------------------------------------------------- ズーム（メニュー［表示］・ステータスバー）

    /// <summary>
    /// ズームを頼まれた（ズームの状態は子ウィンドウのキャンバスが持つので、メインウィンドウが受けて、アクティブな画像のキャンバスに伝える。設計書 5.6）
    /// </summary>
    public event EventHandler<ZoomRequest>? ZoomRequested;

    private bool CanZoom => !IsBusy && ActiveDocument is not null;

    /// <summary>［表示］→［表示拡大］ / ステータスバー［＋］ / Ctrl++（中央が中心）</summary>
    [RelayCommand(CanExecute = nameof(CanZoom))]
    private void ZoomIn() => ZoomRequested?.Invoke(this, new ZoomRequest(ZoomAction.In));

    /// <summary>［表示］→［表示縮小］ / ステータスバー［－］ / Ctrl+-（中央が中心）</summary>
    [RelayCommand(CanExecute = nameof(CanZoom))]
    private void ZoomOut() => ZoomRequested?.Invoke(this, new ZoomRequest(ZoomAction.Out));

    /// <summary>［表示］→［全体表示］ / ステータスバー［全体］ / Ctrl+0</summary>
    [RelayCommand(CanExecute = nameof(CanZoom))]
    private void ZoomToFit() => ZoomRequested?.Invoke(this, new ZoomRequest(ZoomAction.Fit));

    /// <summary>［表示］→［100%］ / ステータスバー［100%］ / Ctrl+1</summary>
    [RelayCommand(CanExecute = nameof(CanZoom))]
    private void ZoomToActualSize() => ZoomRequested?.Invoke(this, new ZoomRequest(ZoomAction.ActualSize));

    /// <summary>
    /// 指定の倍率（%）にする（中央が中心。ステータスバーのスライダーと倍率の入力欄。設計書 F-03）。
    /// 範囲（DocumentViewModel.MinZoomPercent〜MaxZoomPercent）に収めるのはキャンバス
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanZoomToPercent))]
    private void ZoomToPercent(double percent) => ZoomRequested?.Invoke(this, ZoomRequest.ToPercent(percent));

    private bool CanZoomToPercent(double percent) => CanZoom && double.IsFinite(percent) && percent > 0;

    // ---------------------------------------------------------------- ステータスバーの倍率の操作（設計書 4.2・F-03。実装計画書 23-2）

    /// <summary>ステータスバーのスライダーと倍率の入力欄を使えるか（画像があり、読み込み中・編集の確定中でない。ボタンはコマンドで決まる）</summary>
    public bool IsZoomEnabled => CanZoom;

    /// <summary>
    /// 倍率の入力欄の文字（例「37%」。画像が無い・まだ描いていなければ空）。
    /// 入れた文字は ZoomPercentParser で読み、範囲（キャンバスが書いた値）に収めて、その倍率にする。
    /// 読めなかったときも、入れた倍率が今と同じときも、今の倍率を出し直す（倍率が変わったときは、キャンバスが描いた後にもう一度出す）
    /// </summary>
    public string ZoomText
    {
        get => ActiveDocument is { ZoomPercent: > 0 } document ? FormatZoomPercent(document.ZoomPercent) : "";
        set
        {
            if (CanZoom && ActiveDocument is { MaxZoomPercent: > 0 } document
                && ZoomPercentParser.TryParse(value, document.MinZoomPercent, document.MaxZoomPercent, out double percent))
            {
                ZoomToPercent(percent);
            }
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 倍率のスライダーの位置（0〜1。目盛りは対数。ZoomSlider）。動かすと、その位置の倍率にする（中央が中心）。
    /// 範囲がまだ分からない（画像が無い・まだ描いていない）ときは 0
    /// </summary>
    public double ZoomSliderPosition
    {
        get => ActiveDocument is { MaxZoomPercent: > 0 } document
            ? ZoomSlider.ToPosition(document.ZoomPercent, document.MinZoomPercent, document.MaxZoomPercent)
            : 0;
        set
        {
            if (CanZoom && ActiveDocument is { MaxZoomPercent: > 0 } document && double.IsFinite(value))
                ZoomToPercent(ZoomSlider.ToPercent(value, document.MinZoomPercent, document.MaxZoomPercent));
        }
    }

    /// <summary>倍率のスライダーの目盛り: 100% の位置に 1 つ（範囲が分からないときは無し。Q24 ③）</summary>
    public DoubleCollection ZoomSliderTicks
    {
        get
        {
            var ticks = new DoubleCollection();
            if (ActiveDocument is { MaxZoomPercent: > 0 } document && document.MinZoomPercent < 100 && 100 < document.MaxZoomPercent)
                ticks.Add(ZoomSlider.ToPosition(100, document.MinZoomPercent, document.MaxZoomPercent));
            ticks.Freeze();
            return ticks;
        }
    }

    /// <summary>倍率の入力欄へのフォーカスを頼まれた（［表示］→［表示サイズ…］。入力欄は View が持つので、メインウィンドウが受ける）</summary>
    public event EventHandler? ZoomInputFocusRequested;

    /// <summary>［表示］→［表示サイズ…］: ステータスバーの倍率の入力欄にフォーカスを移し、数字を選んだ状態にする（Q24 ⑤）</summary>
    [RelayCommand(CanExecute = nameof(CanZoom))]
    private void ShowZoomInput() => ZoomInputFocusRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>アクティブな画像の倍率か範囲が変わった（キャンバスが描いた）とき、倍率の操作の表示を更新する</summary>
    private void NotifyZoomChanged()
    {
        OnPropertyChanged(nameof(ZoomText));
        OnPropertyChanged(nameof(ZoomSliderPosition));
        OnPropertyChanged(nameof(ZoomSliderTicks));
    }

    // ---------------------------------------------------------------- 道具（設計書 F-03。全画像で共通）

    /// <summary>道具のボタン（登録順）</summary>
    public IReadOnlyList<ToolItemViewModel> ToolItems { get; }

    /// <summary>今の道具（全画像で共通。子ウィンドウのキャンバスが、この種類の実体を作る）</summary>
    [ObservableProperty]
    private ICanvasToolFactory? _currentTool;

    partial void OnCurrentToolChanged(ICanvasToolFactory? value)
    {
        foreach (var item in ToolItems) item.IsSelected = ReferenceEquals(item.Factory, value);
    }

    /// <summary>画像が無いときと、読み込み中は、道具を切り替えられない（設計書 4.2）</summary>
    private bool CanSelectTool(ToolItemViewModel? item) => !IsBusy && ActiveDocument is not null && item is not null;

    /// <summary>道具のボタン</summary>
    [RelayCommand(CanExecute = nameof(CanSelectTool))]
    private void SelectTool(ToolItemViewModel? item)
    {
        if (CanSelectTool(item)) CurrentTool = item!.Factory;
    }

    /// <summary>道具のキー（M / H など。修飾キーなし）。その道具にしたら true</summary>
    public bool SelectToolByShortcut(Key key)
    {
        var item = ToolItems.FirstOrDefault(t => t.Factory.Shortcut == key);
        if (!CanSelectTool(item)) return false;
        CurrentTool = item!.Factory;
        return true;
    }

    // ---------------------------------------------------------------- 選択範囲（メニュー［選択範囲］。設計書 F-04）

    private bool CanEditSelection => !IsBusy && ActiveDocument is not null;

    /// <summary>
    /// ［選択範囲］→［すべて選択］ / Ctrl+A。比率が自由なら画像全体、比率があれば、その比率でいちばん大きい矩形を中央に置く
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void SelectAll()
    {
        if (ActiveDocument is { } document && !IsBusy)
            document.Selection = CropFrameCalculator.Initial(document.SelectionRules);
    }

    private bool CanDeselect => CanEditSelection && ActiveDocument?.Selection is not null;

    /// <summary>［選択範囲］→［選択の取り消し］ / Ctrl+D（選択範囲が無いときは無効。設計書 4.2）</summary>
    [RelayCommand(CanExecute = nameof(CanDeselect))]
    private void Deselect()
    {
        if (CanDeselect) ActiveDocument!.Selection = null;
    }

    /// <summary>［選択範囲］→［領域選択］: 「選択」の道具にする（M と同じ）</summary>
    [RelayCommand(CanExecute = nameof(CanUseSelectTool))]
    private void UseSelectTool()
    {
        if (CanUseSelectTool()) CurrentTool = SelectToolItem!.Factory;
    }

    private ToolItemViewModel? SelectToolItem => ToolItems.FirstOrDefault(t => t.Factory.Id == SelectToolFactory.ToolId);

    private bool CanUseSelectTool() => CanSelectTool(SelectToolItem);

    // ---------------------------------------------------------------- 元に戻す・やり直し（メニュー［編集］・ツールバー。設計書 F-07）

    private bool CanUndo => !IsBusy && ActiveDocument?.CanUndo == true;

    private bool CanRedo => !IsBusy && ActiveDocument?.CanRedo == true;

    /// <summary>［編集］→［元に戻す］ / ツールバー / Ctrl+Z: アクティブな画像の履歴を 1 段戻す（画像ごとの履歴）</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private Task UndoAsync()
    {
        if (!CanUndo) return Task.CompletedTask;
        StatusMessage = null;
        return ActiveDocument!.UndoAsync();
    }

    /// <summary>［編集］→［やり直し］ / ツールバー / Ctrl+Y・Ctrl+Shift+Z</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private Task RedoAsync()
    {
        if (!CanRedo) return Task.CompletedTask;
        StatusMessage = null;
        return ActiveDocument!.RedoAsync();
    }

    /// <summary>メニュー［編集］の［元に戻す］の文字（例: 「元に戻す: 切り抜き(_U)」。設計書 F-07）</summary>
    public string UndoHeader => HistoryHeader(ActiveDocument?.UndoName, Strings.Menu_Edit_Undo, Strings.Menu_Edit_UndoNamed);

    /// <summary>メニュー［編集］の［やり直し］の文字（例: 「やり直し: 切り抜き(_R)」）</summary>
    public string RedoHeader => HistoryHeader(ActiveDocument?.RedoName, Strings.Menu_Edit_Redo, Strings.Menu_Edit_RedoNamed);

    /// <summary>ツールバーの［元に戻す］のツールチップ（例: 「元に戻す: 切り抜き (Ctrl+Z)」）</summary>
    public string UndoToolTip => HistoryToolTip(Strings.History_Undo, ActiveDocument?.UndoName, "Ctrl+Z");

    /// <summary>ツールバーの［やり直し］のツールチップ（例: 「やり直し: 切り抜き (Ctrl+Y)」）</summary>
    public string RedoToolTip => HistoryToolTip(Strings.History_Redo, ActiveDocument?.RedoName, "Ctrl+Y");

    /// <summary>
    /// 元に戻す・やり直しのメニューの文字。操作の名前があれば <paramref name="namedFormat"/>（例: 「元に戻す: {0}(_U)」）に名前を入れ、
    /// 無ければ <paramref name="header"/>（例: 「元に戻す(_U)」）。名前の「_」は、アクセスキーの印と見なされないように「__」にする
    /// </summary>
    public static string HistoryHeader(string? operationName, string header, string namedFormat)
        => operationName is null ? header : Messages.Format(namedFormat, operationName.Replace("_", "__"));

    private static string HistoryToolTip(string action, string? operationName, string gesture)
        => operationName is null ? $"{action} ({gesture})" : $"{action}: {operationName} ({gesture})";

    /// <summary>アクティブな画像の履歴が変わったことを、コマンドとメニューの文字に知らせる</summary>
    private void NotifyHistoryChanged()
    {
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(UndoHeader));
        OnPropertyChanged(nameof(RedoHeader));
        OnPropertyChanged(nameof(UndoToolTip));
        OnPropertyChanged(nameof(RedoToolTip));
    }

    // ---------------------------------------------------------------- 画像の編集（メニュー［画像］。設計書 F-04・F-05）

    /// <summary>切り抜きの、元に戻す・やり直しのメニューに出す名前</summary>
    public static string CropEditName => Strings.Edit_Crop;

    private bool CanCrop => !IsBusy && ActiveDocument?.Selection is not null;

    /// <summary>
    /// ［画像］→［選択範囲で切り抜き］ / Ctrl+Shift+X / 編集パネルの［切り抜き］（設計書 F-04）。
    /// 画像を選択範囲の大きさに切り出し、選択範囲を解除して全体表示に戻す。履歴に 1 段積む。選択範囲が無いときは無効
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCrop))]
    private Task CropAsync()
    {
        if (!CanCrop) return Task.CompletedTask;
        var selection = ActiveDocument!.Selection!.Value;
        return ApplyEditAsync(ActiveDocument, CropEditName, (image, token) => Crop.Apply(image, selection, token),
            changedRegion: null, newSelection: null, resetView: true);
    }

    /// <summary>右に 90° 回転の、元に戻す・やり直しのメニューに出す名前（メニューの項目と同じ）</summary>
    public static string RotateRightEditName => Strings.Edit_RotateRight;

    /// <summary>左に 90° 回転の名前</summary>
    public static string RotateLeftEditName => Strings.Edit_RotateLeft;

    /// <summary>左右反転の名前</summary>
    public static string FlipHorizontalEditName => Strings.Edit_FlipHorizontal;

    /// <summary>上下反転の名前</summary>
    public static string FlipVerticalEditName => Strings.Edit_FlipVertical;

    private bool CanEditImage => !IsBusy && ActiveDocument is not null;

    /// <summary>［画像］→［右に 90° 回転］ / Ctrl+R（設計書 F-05。選択範囲は解除し、全体表示に戻す）</summary>
    [RelayCommand(CanExecute = nameof(CanEditImage))]
    private Task RotateRightAsync() => RotateAsync(RotateRightEditName, new ImageOrientation(90, false));

    /// <summary>［画像］→［左に 90° 回転］ / Ctrl+Shift+R</summary>
    [RelayCommand(CanExecute = nameof(CanEditImage))]
    private Task RotateLeftAsync() => RotateAsync(RotateLeftEditName, new ImageOrientation(270, false));

    /// <summary>［画像］→［左右反転］（設計書 F-05。選択範囲は、反転に合わせて位置を移す）</summary>
    [RelayCommand(CanExecute = nameof(CanEditImage))]
    private Task FlipHorizontalAsync() => FlipAsync(FlipHorizontalEditName, horizontal: true);

    /// <summary>［画像］→［上下反転］</summary>
    [RelayCommand(CanExecute = nameof(CanEditImage))]
    private Task FlipVerticalAsync() => FlipAsync(FlipVerticalEditName, horizontal: false);

    /// <summary>回転（幅と高さが入れ替わるので、選択範囲は解除し、全体表示に戻す）</summary>
    private Task RotateAsync(string name, ImageOrientation orientation)
    {
        if (!CanEditImage) return Task.CompletedTask;
        return ApplyEditAsync(ActiveDocument!, name, (image, token) => Orientation.Apply(image, orientation, token),
            changedRegion: null, newSelection: null, resetView: true);
    }

    /// <summary>
    /// 反転（設計書 5.7: 左右反転は (0, true)、上下反転は (180, true)）。
    /// 大きさは変わらないので、表示倍率と位置はそのままにし、選択範囲は反転した位置に移す
    /// </summary>
    private Task FlipAsync(string name, bool horizontal)
    {
        if (!CanEditImage) return Task.CompletedTask;
        var document = ActiveDocument!;
        var orientation = horizontal ? new ImageOrientation(0, true) : new ImageOrientation(180, true);
        var selection = document.Selection is { } s
            ? MirrorSelection(s, document.ImageWidth, document.ImageHeight, horizontal)
            : (PixelRect?)null;
        return ApplyEditAsync(document, name, (image, token) => Orientation.Apply(image, orientation, token),
            changedRegion: null, newSelection: selection, resetView: false);
    }

    /// <summary>画像サイズの変更の、元に戻す・やり直しのメニューに出す名前</summary>
    public static string ResizeEditName => Strings.Edit_Resize;

    /// <summary>
    /// ［画像］→［画像サイズ…］（設計書 F-05）。ダイアログで幅と高さを決め、OK なら Lanczos3 で大きさを変える。
    /// 選択範囲は解除し、全体表示に戻す。今と同じ大きさで OK したときは、何もしない（履歴に積まない）
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEditImage))]
    private Task ResizeImageAsync()
    {
        if (!CanEditImage) return Task.CompletedTask;
        var document = ActiveDocument!;
        var dialog = new ImageSizeDialogViewModel(document.ImageWidth, document.ImageHeight);
        if (!_dialogs.ShowImageSizeDialog(dialog) || dialog.NewSize is not { } size) return Task.CompletedTask;
        if (size == (document.ImageWidth, document.ImageHeight)) return Task.CompletedTask;

        return ApplyEditAsync(document, ResizeEditName, (image, token) => Resize.Apply(image, size.Width, size.Height, token),
            changedRegion: null, newSelection: null, resetView: true);
    }

    // ---------------------------------------------------------------- メニュー［フィルター］（設計書 F-06）

    /// <summary>登録されたフィルター（登録順。メニュー［フィルター］の元。編集パネルの選択欄は FilterPanel.Filters）</summary>
    public IReadOnlyList<IImageFilter> Filters { get; }

    private bool CanSelectFilter(IImageFilter? filter) => CanEditImage && filter is { Parameters.Count: > 0 };

    /// <summary>
    /// メニュー［フィルター］の「…」の付いた項目（パラメーターのあるフィルター）: 編集パネルの「フィルター」をそのフィルターにして開く。
    /// かけるのは、編集パネルで値を変えて［適用］したとき
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSelectFilter))]
    private void SelectFilter(IImageFilter? filter)
    {
        if (!CanSelectFilter(filter)) return;
        FilterPanel.Choose(filter!); // 同じフィルターを選び直したら、休みをやめる（既定値で画像が変わるフィルター）
        FilterPanel.IsExpanded = true;
    }

    private bool CanApplyFilter(IImageFilter? filter) => CanEditImage && filter is { Parameters.Count: 0 };

    /// <summary>
    /// メニュー［フィルター］の「…」の無い項目（パラメーターの無いフィルター）と、ネガポジ反転の Ctrl+I（設計書 F-06）:
    /// 編集パネルを通さず、すぐに対象（選択範囲。無ければ画像全体）にかけて確定する。履歴に 1 段積み、名前はフィルターの表示名。
    /// 選択範囲はそのまま。編集パネルでプレビュー中なら、画像が変わるので、パネルがプレビューをやめて値を既定値に戻す
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApplyFilter))]
    private Task ApplyFilterAsync(IImageFilter? filter)
    {
        if (!CanApplyFilter(filter)) return Task.CompletedTask;
        var document = ActiveDocument!;
        var selection = document.Selection;
        return ApplyEditAsync(document, filter!.DisplayName,
            (image, token) => RegionFilter.Apply(image, selection, filter, ParameterValues.Empty, FilterContext.ForExport(token)),
            changedRegion: selection, newSelection: selection, resetView: false);
    }

    /// <summary>
    /// 反転した画像での選択範囲: 左右反転なら X を W − X − 幅 に、上下反転なら Y を H − Y − 高さ にする（大きさは変えない）
    /// </summary>
    public static PixelRect MirrorSelection(PixelRect selection, int imageWidth, int imageHeight, bool horizontal)
        => horizontal
            ? selection with { X = imageWidth - selection.X - selection.Width }
            : selection with { Y = imageHeight - selection.Y - selection.Height };

    /// <summary>
    /// アクティブな画像に編集を確定させる（メニューのコマンドの共通の入り口）。前の操作の知らせ（M09 など）は消す。
    /// 確定中は、DocumentViewModel.IsBusy を見て、アプリ全体を確定中にする
    /// </summary>
    private Task ApplyEditAsync(DocumentViewModel document, string name, Func<ImageBuffer, CancellationToken, ImageBuffer> edit,
        PixelRect? changedRegion, PixelRect? newSelection, bool resetView)
    {
        if (IsBusy) return Task.CompletedTask;
        StatusMessage = null;
        return document.ApplyEditAsync(name, edit, changedRegion, newSelection, resetView);
    }

    // ---------------------------------------------------------------- 選択範囲の比率（編集パネルの「選択範囲」。設計書 F-04）

    private AspectOptionViewModel _selectedAspect;

    /// <summary>決まった比率を縦長（3:4 など）にしているか（［縦横を入れ替え］。決まった比率を選び直しても保つ）</summary>
    private bool _aspectPortrait;

    /// <summary>カスタムの比率（幅:高さ。1〜SelectionAspectData.MaxRatioLength）</summary>
    private int _customAspectWidth = 1, _customAspectHeight = 1;

    /// <summary>比率の選択欄の項目（自由 / 元画像と同じ / 1:1 / 4:3 / 3:2 / 16:9 / カスタム）</summary>
    public IReadOnlyList<AspectOptionViewModel> AspectOptions { get; }

    /// <summary>
    /// 選んでいる比率。変えたら、設定に保存し、開いているすべての画像の選択範囲を新しい比率に合わせ直す
    /// （比率は全画像で共通。中心と面積をなるべく保つ）。決まった比率からカスタムにしたときは、その比率から始める
    /// </summary>
    public AspectOptionViewModel SelectedAspect
    {
        get => _selectedAspect;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedAspect) || !AspectOptions.Contains(value)) return;
            if (value.Choice == AspectChoice.Custom && _selectedAspect.Choice == AspectChoice.Preset)
            {
                (_customAspectWidth, _customAspectHeight) = _selectedAspect.Oriented(_aspectPortrait);
                OnPropertyChanged(nameof(CustomAspectWidthText));
                OnPropertyChanged(nameof(CustomAspectHeightText));
            }
            _selectedAspect = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCustomAspect));
            ApplySelectionAspect();
        }
    }

    /// <summary>カスタムの比率を選んでいるか（幅:高さの入力欄を出す）</summary>
    public bool IsCustomAspect => _selectedAspect.Choice == AspectChoice.Custom;

    /// <summary>カスタムの比率の幅（Enter かフォーカスが外れたときに当てはめる。1〜10000 に収め、整数でなければ元に戻す）</summary>
    public string CustomAspectWidthText
    {
        get => _customAspectWidth.ToString(CultureInfo.InvariantCulture);
        set => SetCustomAspect(value, isWidth: true);
    }

    /// <summary>カスタムの比率の高さ</summary>
    public string CustomAspectHeightText
    {
        get => _customAspectHeight.ToString(CultureInfo.InvariantCulture);
        set => SetCustomAspect(value, isWidth: false);
    }

    /// <summary>今の選択を、設定に保存する形にしたもの</summary>
    public SelectionAspectData CurrentSelectionAspect
    {
        get
        {
            switch (_selectedAspect.Choice)
            {
                case AspectChoice.Original:
                    return SelectionAspectData.Original();
                case AspectChoice.Preset:
                    var (width, height) = _selectedAspect.Oriented(_aspectPortrait);
                    return SelectionAspectData.Fixed(width, height);
                case AspectChoice.Custom:
                    return SelectionAspectData.Fixed(_customAspectWidth, _customAspectHeight);
                default:
                    return SelectionAspectData.Free();
            }
        }
    }

    /// <summary>［縦横を入れ替え］できるか: 幅と高さの違う比率（決まった比率かカスタム）を選んでいる</summary>
    private bool CanSwapAspect() => CurrentSelectionAspect is { Kind: SelectionAspectData.FixedKind } a && a.Width != a.Height;

    /// <summary>［縦横を入れ替え］: 4:3 ↔ 3:4 など。選択範囲も、入れ替えた比率に合わせ直す</summary>
    [RelayCommand(CanExecute = nameof(CanSwapAspect))]
    private void SwapAspect()
    {
        if (!CanSwapAspect()) return;
        if (_selectedAspect.Choice == AspectChoice.Custom)
        {
            (_customAspectWidth, _customAspectHeight) = (_customAspectHeight, _customAspectWidth);
            OnPropertyChanged(nameof(CustomAspectWidthText));
            OnPropertyChanged(nameof(CustomAspectHeightText));
        }
        else
        {
            _aspectPortrait = !_aspectPortrait;
            foreach (var option in AspectOptions) option.UpdateLabel(_aspectPortrait);
        }
        ApplySelectionAspect();
    }

    /// <summary>
    /// 保存してある比率から、選択欄の状態を作る。決まった比率（縦長も）は、その項目にする。
    /// それ以外の fixed はカスタム（カスタムで 4:3 を入れたものは、次に起動したときは 4:3 の項目になる）
    /// </summary>
    private void LoadSelectionAspect(SelectionAspectData data)
    {
        var option = AspectOptions[0];
        if (data.Kind == SelectionAspectData.OriginalKind)
        {
            option = AspectOptions.First(o => o.Choice == AspectChoice.Original);
        }
        else if (data is { Kind: SelectionAspectData.FixedKind, IsValid: true })
        {
            var preset = AspectOptions.FirstOrDefault(o => o.Choice == AspectChoice.Preset
                && ((o.Width, o.Height) == (data.Width, data.Height) || (o.Height, o.Width) == (data.Width, data.Height)));
            if (preset is not null)
            {
                option = preset;
                _aspectPortrait = data.Width < data.Height;
            }
            else
            {
                option = AspectOptions.First(o => o.Choice == AspectChoice.Custom);
                (_customAspectWidth, _customAspectHeight) = (data.Width, data.Height);
            }
        }
        _selectedAspect = option;
        foreach (var o in AspectOptions) o.UpdateLabel(_aspectPortrait);
    }

    private void SetCustomAspect(string? text, bool isWidth)
    {
        if (SelectionPanelViewModel.TryParseInput(text, out int value))
        {
            value = Math.Clamp(value, 1, SelectionAspectData.MaxRatioLength);
            int old = isWidth ? _customAspectWidth : _customAspectHeight;
            if (isWidth) _customAspectWidth = value;
            else _customAspectHeight = value;
            if (value != old && IsCustomAspect) ApplySelectionAspect();
        }

        // 整数でない・収めた値になったときも、今の値を出し直す
        OnPropertyChanged(isWidth ? nameof(CustomAspectWidthText) : nameof(CustomAspectHeightText));
    }

    /// <summary>今の比率を設定に保存し、開いているすべての画像の選択範囲を合わせ直す</summary>
    private void ApplySelectionAspect()
    {
        Settings.SelectionAspect = CurrentSelectionAspect;
        SaveSettingsQuietly();
        foreach (var document in Documents) document.RefitSelection();
        SwapAspectCommand.NotifyCanExecuteChanged();
    }

    // ---------------------------------------------------------------- 保存（設計書 F-08・F-10）

    private bool CanExport => !IsBusy && ActiveDocument is not null;

    /// <summary>
    /// ［ファイル］→［保存…］ / ツールバー［保存］ / Ctrl+E: アクティブな画像を対象に、保存のダイアログを開く。
    /// ダイアログは、前回［保存］を押したときの出力先と設定で開く。保存の処理はダイアログの中で行う
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private void Export()
    {
        if (!CanExport) return;
        var dialog = CreateExportDialog(ActiveDocument!);
        _dialogs.ShowExportDialog(dialog);
        RememberExportDialogView(dialog);
    }

    /// <summary>
    /// ［ファイル］→［すべて保存…］ / Ctrl+Shift+E（設計書 F-11）: 保存のダイアログを一括保存の形で開く。
    /// 対象は開いているすべての画像（開いた順。保存済みかどうかにかかわらず）。プレビューと保存サイズはアクティブな画像のもの
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasDocumentsAndIdle))]
    private void ExportAll()
    {
        if (!HasDocumentsAndIdle) return;
        var dialog = CreateExportDialog(ActiveDocument ?? Documents[0], Documents.ToList());
        _dialogs.ShowExportDialog(dialog);
        RememberExportDialogView(dialog);
    }

    /// <summary>
    /// 一括保存が終わった（ダイアログを閉じた後に来る）: 出力先と保存の設定を設定に記録し、結果を知らせる（設計書 F-11）。
    /// 中止したらステータスバーに M12。出力先が無くなって止めたら M06（ステータスバーに M11）。
    /// それ以外は M11（失敗があれば警告で、失敗したファイル名を並べる。ステータスバーにも M11）
    /// </summary>
    private void OnBatchFinished(object? sender, BatchResult result)
    {
        if (sender is not ExportDialogViewModel dialog) return;
        RecordExportSettings(dialog);

        var finished = Messages.M11_BatchFinished(result.SucceededCount, result.FailedCount, FileSizeFormatter.Format(result.TotalBytes));
        if (result.Cancelled)
        {
            StatusMessage = Messages.M12_BatchCancelled(result.SucceededCount);
            return;
        }

        StatusMessage = finished;
        if (result.OutputFolderMissing)
            _dialogs.ShowError(Messages.M06_OutputFolderNotFound(dialog.OutputFolder ?? ""));
        else if (result.FailedCount > 0)
            _dialogs.ShowWarning(BatchFinishedMessage(result));
        else
            _dialogs.ShowInfo(finished);
    }

    /// <summary>
    /// M11 の文。失敗があれば、続けて失敗したファイル名と理由を 1 行ずつ並べる（設計書 F-11）
    /// </summary>
    public static string BatchFinishedMessage(BatchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var message = Messages.M11_BatchFinished(result.SucceededCount, result.FailedCount, FileSizeFormatter.Format(result.TotalBytes));
        var failed = result.Items.Where(i => !i.Succeeded).Select(i => Messages.Format(Strings.M11_FailedItem, i.FileName, i.Error)).ToList();
        return failed.Count == 0 ? message : message + "\n\n" + Strings.M11_FailedHeader + "\n" + string.Join("\n", failed);
    }

    /// <summary>
    /// 保存のダイアログの大きさと、プレビューの比較のしかたを覚える（［キャンセル］で閉じたときも。
    /// 画面の見た目の状態で、保存の設定ではないため）。変わっていなければ、設定ファイルを書かない
    /// </summary>
    private void RememberExportDialogView(ExportDialogViewModel dialog)
    {
        if (dialog.DialogWidth == Settings.ExportDialogWidth && dialog.DialogHeight == Settings.ExportDialogHeight
            && dialog.IsSideBySide == Settings.ExportPreviewSideBySide)
        {
            return;
        }
        Settings.ExportDialogWidth = dialog.DialogWidth;
        Settings.ExportDialogHeight = dialog.DialogHeight;
        Settings.ExportPreviewSideBySide = dialog.IsSideBySide;
        SaveSettingsQuietly();
    }

    /// <summary>
    /// 保存のダイアログの ViewModel を作る（保存できたら OnExported、一括保存が終わったら OnBatchFinished で設定に記録する）。
    /// batchDocuments を渡すと一括保存の形になる
    /// </summary>
    private ExportDialogViewModel CreateExportDialog(DocumentViewModel document, IReadOnlyList<DocumentViewModel>? batchDocuments = null)
    {
        var dialog = new ExportDialogViewModel(document, Settings.OutputFolder, Settings.Export.ToExportSettings(),
            _exporter, _dialogs, _log, rememberedSizeLimitKB: Settings.Export.SizeLimitKB, batchDocuments: batchDocuments,
            presets: Settings.ExportPresets, presetsChanged: SaveSettingsQuietly)
        {
            DialogWidth = Settings.ExportDialogWidth,
            DialogHeight = Settings.ExportDialogHeight,
            IsSideBySide = Settings.ExportPreviewSideBySide,
        };
        dialog.Saved += OnExported;
        dialog.BatchFinished += OnBatchFinished;
        return dialog;
    }

    /// <summary>
    /// 保存できた: 出力先と保存の設定を設定に記録し（ダイアログは、次はこの設定で開く。設計書 F-08）、
    /// ステータスバーに M04 を出す。［キャンセル］で閉じたときはここに来ないので、何も記録しない
    /// </summary>
    private void OnExported(object? sender, ExportResult result)
    {
        if (sender is not ExportDialogViewModel dialog) return;
        RecordExportSettings(dialog);
        StatusMessage = ExportDialogViewModel.SavedMessage(result);
    }

    /// <summary>ダイアログの出力先と保存の設定を、設定に記録する（［保存］を押して実行したとき。設計書 F-08）</summary>
    private void RecordExportSettings(ExportDialogViewModel dialog)
    {
        Settings.OutputFolder = dialog.OutputFolder;
        Settings.Export = ExportSettingsData.From(dialog.Settings, dialog.SizeLimitKB); // 上限は「品質を指定」のときも覚えておく
        SaveSettingsQuietly();
    }

    // ---------------------------------------------------------------- 閉じる

    private bool CanClose(DocumentViewModel? document) => !IsBusy && (document ?? ActiveDocument) is not null;

    /// <summary>
    /// 画像を閉じる（設計書 F-02）。メニュー［ファイル］→［閉じる］ / Ctrl+W はアクティブな画像を（引数は null）、
    /// 子ウィンドウの［閉じる］はその画像を閉じる。ファイルは削除しない。
    /// 閉じた画像への参照はすべて外す（画像・表示用画像・履歴を手放すため。設計書 5.10-11）。
    /// 保存していない編集があれば、M16 で確認する（［いいえ］なら閉じない）
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close(DocumentViewModel? document)
    {
        document ??= ActiveDocument;
        if (document is null || IsBusy) return;

        int index = Documents.IndexOf(document);
        if (index < 0) return;
        if (document.HasUnexportedEdits && !_dialogs.Confirm(Messages.M16_ConfirmClose(document.FileName))) return;

        StatusMessage = null; // 前の操作の知らせ（M09 など）を残さない
        Documents.RemoveAt(index);
        if (ActiveDocument == document)
        {
            // 次の画像（無ければ前の画像）をアクティブにする
            ActiveDocument = Documents.Count > 0 ? Documents[Math.Min(index, Documents.Count - 1)] : null;
        }
    }

    /// <summary>
    /// ［ファイル］→［すべて閉じる］（設計書 F-02）。開いている画像をすべて閉じ、参照をすべて外す。ファイルは削除しない。
    /// 保存していない編集がある画像があれば、M16（すべて閉じる）で枚数を出して 1 回だけ確認する（［いいえ］なら 1 枚も閉じない）
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasDocumentsAndIdle))]
    private void CloseAll()
    {
        if (!HasDocumentsAndIdle) return;
        int unexported = Documents.Count(d => d.HasUnexportedEdits);
        if (unexported > 0 && !_dialogs.Confirm(Messages.M16_ConfirmCloseAll(unexported))) return;
        StatusMessage = null;
        ActiveDocument = null;
        foreach (var document in Documents) document.PropertyChanged -= OnDocumentPropertyChanged; // Clear は外した画像を知らせない
        Documents.Clear();
    }

    // ---------------------------------------------------------------- 終了

    /// <summary>終了を頼まれた（メインウィンドウが受けて閉じる。閉じるときの処理はウィンドウの Closing に集める）</summary>
    public event EventHandler? ExitRequested;

    private bool CanExit => !IsBusy;

    /// <summary>
    /// メニュー［ファイル］→［終了］（設計書 F-13）。メインウィンドウを閉じるだけで、確認（M17）は、
    /// ［×］・Alt+F4 と同じく、ウィンドウの Closing から ConfirmExit で行う
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExit))]
    private void Exit() => ExitRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// 終了してよいか（設計書 F-13）。保存していない編集がある画像が 1 枚でもあれば M17 で確認し、［はい］なら true。
    /// 無ければ確認せずに true。メインウィンドウの Closing から呼ぶ（終了の操作はどれもここを通る）
    /// </summary>
    public bool ConfirmExit()
        => !Documents.Any(d => d.HasUnexportedEdits) || _dialogs.Confirm(Messages.M17_ConfirmExit);

    // ---------------------------------------------------------------- アプリの情報（メニュー［ヘルプ］。設計書 F-15）

    /// <summary>
    /// メニュー［ヘルプ］→［このアプリについて］: アプリ名・バージョン・著作権表記を、タイトル「webDeza について」のメッセージで出す
    /// （StoreReleaseKit の 3.3。読み込み中でも出せる）
    /// </summary>
    [RelayCommand]
    private void ShowAbout()
        => _dialogs.ShowMessage(AppInfoProvider.CreateAboutMessage(), Messages.Format(Strings.Title_About, AppInfoProvider.GetProductName()));

    /// <summary>
    /// メニュー［ヘルプ］→［ライセンス情報］: アプリと同じフォルダの ThirdPartyNotices.txt を既定のアプリ（メモ帳など）で開く。
    /// 開けなければ M30（タイトル「ライセンス情報」）を出し、ログに書く（StoreReleaseKit の 3.3）
    /// </summary>
    [RelayCommand]
    private void OpenThirdPartyNotices()
    {
        var path = AppInfoProvider.ThirdPartyNoticesPath;
        try
        {
            _dialogs.OpenWithDefaultApp(path);
        }
        catch (Exception ex)
        {
            _log.Error($"Open third-party notices: {path}", ex);
            _dialogs.ShowMessage(Messages.M30_LicenseOpenFailed(path, ex.Message), Strings.Title_License);
        }
    }

    /// <summary>
    /// メニュー［ヘルプ］→［使い方］: 表示言語の使い方ガイド（日本語なら UserGuide_ja.md、それ以外は UserGuide.md）を既定のブラウザーで開く。
    /// 開けなければ M31（タイトル「使い方」）を出し、ログに書く（StoreReleaseKit の 3.3）
    /// </summary>
    [RelayCommand]
    private void OpenUserGuide()
    {
        var url = AppInfoProvider.UserGuideUrl;
        try
        {
            _dialogs.OpenWithDefaultApp(url);
        }
        catch (Exception ex)
        {
            _log.Error($"Open user guide: {url}", ex);
            _dialogs.ShowMessage(Messages.M31_UserGuideOpenFailed(url, ex.Message), Strings.Title_UserGuide);
        }
    }

    // ---------------------------------------------------------------- 表示の言語（メニュー［表示］→［言語 (Language)］。設計書 F-16）

    /// <summary>今の画面の言語（"ja" か "en"。起動の最初に決めたもので、起動中は変わらない）</summary>
    public string RunningLanguage { get; }

    /// <summary>次の起動で使う言語（設定で選んだ言語。選んでいなければ今の画面の言語）。メニューのチェックはこれに付ける</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJapaneseSelected), nameof(IsEnglishSelected))]
    private string _selectedLanguage;

    /// <summary>［日本語］にチェックを付けるか</summary>
    public bool IsJapaneseSelected => SelectedLanguage == DisplayLanguage.Japanese;

    /// <summary>［English］にチェックを付けるか</summary>
    public bool IsEnglishSelected => SelectedLanguage == DisplayLanguage.English;

    /// <summary>
    /// メニュー［表示］→［言語 (Language)］の［日本語］［English］（引数は "ja" か "en"）。
    /// 選んである言語と同じなら何もしない。違えば設定に保存し、今の画面の言語と違うときは M32（次の起動から切り替わる）を出す
    /// （今の画面の言語に戻したときは、もう切り替わらないので出さない）。読み込み中でも選べる。
    /// メニューの項目は、クリックするとチェックが切り替わる（IsCheckable）ので、何もしないときもチェックの状態を知らせ直して、
    /// 選んである言語のチェックに戻す
    /// </summary>
    [RelayCommand]
    private void SelectLanguage(string? language)
    {
        var selected = DisplayLanguage.Normalize(language);
        if (selected is null || selected == SelectedLanguage)
        {
            OnPropertyChanged(nameof(IsJapaneseSelected));
            OnPropertyChanged(nameof(IsEnglishSelected));
            return;
        }

        SelectedLanguage = selected;
        Settings.Language = selected;
        SaveSettingsQuietly();
        _log.Write($"Display language selected: {selected} (running: {RunningLanguage})");
        if (selected != RunningLanguage)
            _dialogs.ShowInfo(Messages.M32_LanguageChanged);
    }

    // ---------------------------------------------------------------- 画面のテーマ（メニュー［表示］→［テーマ］。設計書 F-12）

    /// <summary>今のテーマ（"dark"・"light"・"system"）。メニューのチェックはこれに付ける</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDarkThemeSelected), nameof(IsLightThemeSelected), nameof(IsSystemThemeSelected))]
    private string _selectedTheme;

    /// <summary>［ダーク］にチェックを付けるか</summary>
    public bool IsDarkThemeSelected => SelectedTheme == DisplayTheme.Dark;

    /// <summary>［ライト］にチェックを付けるか</summary>
    public bool IsLightThemeSelected => SelectedTheme == DisplayTheme.Light;

    /// <summary>［Windows の設定に合わせる］にチェックを付けるか</summary>
    public bool IsSystemThemeSelected => SelectedTheme == DisplayTheme.System;

    /// <summary>テーマを切り替えるよう頼まれた（引数は新しいテーマ。App が受けて、その場でアプリのテーマを変える）</summary>
    public event EventHandler<string>? ThemeChangeRequested;

    /// <summary>
    /// メニュー［表示］→［テーマ］の［ダーク］［ライト］［Windows の設定に合わせる］（引数は "dark"・"light"・"system"）。
    /// 選んであるテーマと同じなら何もしない。違えば、その場で切り替えて設定に保存する（メッセージは出さない）。読み込み中でも選べる。
    /// メニューの項目は、クリックするとチェックが切り替わる（IsCheckable）ので、何もしないときもチェックの状態を知らせ直して、
    /// 選んであるテーマのチェックに戻す
    /// </summary>
    [RelayCommand]
    private void SelectTheme(string? theme)
    {
        var selected = DisplayTheme.Normalize(theme);
        if (selected is null || selected == SelectedTheme)
        {
            OnPropertyChanged(nameof(IsDarkThemeSelected));
            OnPropertyChanged(nameof(IsLightThemeSelected));
            OnPropertyChanged(nameof(IsSystemThemeSelected));
            return;
        }

        SelectedTheme = selected;
        Settings.Theme = selected;
        ThemeChangeRequested?.Invoke(this, selected);
        SaveSettingsQuietly();
        _log.Write($"Theme selected: {selected}");
    }

    // ---------------------------------------------------------------- 設定の管理（メニュー［ファイル］→［設定］。設計書 F-17）

    /// <summary>
    /// メインウィンドウを既定の位置と大きさに戻すよう頼まれた（設定を既定値に戻したとき。メインウィンドウが受けて、
    /// 最大化を解き、既定の大きさで今のモニターの中央に置く）
    /// </summary>
    public event EventHandler? WindowPlacementResetRequested;

    private bool CanManageSettings => !IsBusy;

    /// <summary>
    /// ［ファイル］→［設定］→［既定値に戻す…］: 項目のまとまりを選ぶダイアログを出し、選んだまとまりだけを既定値にする（Q22 ③）。
    /// 戻したら、すぐに画面に反映する（ウィンドウは既定の位置と大きさにする。比率は「自由」にし、今の選択範囲はそのまま）。
    /// 設定を保存し、ステータスバーに M33 を出す。表示の言語は戻さない（Q22 ④）。読み込み中・編集の確定中は選べない
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanManageSettings))]
    private void ResetSettings()
    {
        if (!CanManageSettings) return;
        var dialog = SettingsCategoryDialogViewModel.ForReset();
        if (!_dialogs.ShowSettingsCategoryDialog(dialog)) return;
        var categories = dialog.SelectedCategories;
        if (categories == SettingsCategory.None) return;

        _settingsService.Reset(Settings, categories);
        if (categories.HasFlag(SettingsCategory.SelectionAspect)) ShowStoredSelectionAspect();
        if (categories.HasFlag(SettingsCategory.FilterPresets)) FilterPanel.RefreshPresets();
        SaveSettingsQuietly();
        if (categories.HasFlag(SettingsCategory.Window)) WindowPlacementResetRequested?.Invoke(this, EventArgs.Empty);

        StatusMessage = Messages.M33_SettingsReset(categories);
        _log.Write($"Settings reset: {categories}");
    }

    /// <summary>
    /// ［ファイル］→［設定］→［書き出し…］: 書き出し先を選び（ファイル名の初めは webDeza-settings_yyyyMMdd.json）、設定を書き出す。
    /// ウィンドウの位置と大きさ・保存のダイアログの大きさ・表示の言語は書かない（Q23 ⑤）。書けたらステータスバーに M40、書けなければ M36
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanManageSettings))]
    private void ExportSettings()
    {
        if (!CanManageSettings) return;
        var fileName = $"webDeza-settings_{_time.GetLocalNow():yyyyMMdd}.json";
        if (_dialogs.ShowExportSettingsDialog(fileName) is not { } path) return;

        try
        {
            _settingsService.ExportTo(Settings, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            _log.Error($"Settings export failed: {path}", ex);
            _dialogs.ShowError(Messages.M36_SettingsExportFailed(ex.Message));
            return;
        }
        StatusMessage = Messages.M40_SettingsExported(Path.GetFileName(path));
        _log.Write($"Settings exported: {path}");
    }

    /// <summary>
    /// ［ファイル］→［設定］→［読み込み…］: ファイルを選び、ファイルにあるまとまりを選ぶダイアログ（最初はすべてオン）を出して、
    /// 選んだまとまりだけを置き換える。プリセットは足し、同じ名前は読み込んだもので上書きする（Q23 ⑥）。
    /// すぐに画面に反映し（比率の選択欄と選択範囲、フィルターのプリセットの選択欄）、設定を保存して、ステータスバーに M38 を出す。
    /// webDeza の設定でない・壊れているファイルは M37
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanManageSettings))]
    private void ImportSettings()
    {
        if (!CanManageSettings) return;
        if (_dialogs.ShowImportSettingsDialog() is not { } path) return;

        SettingsImportResult result;
        try
        {
            result = _settingsService.ImportFrom(path);
        }
        catch (SettingsImportException ex)
        {
            _log.Error($"Settings import failed: {path}", ex);
            _dialogs.ShowError(Messages.M37_SettingsImportFailed(ex.Message));
            return;
        }

        var dialog = SettingsCategoryDialogViewModel.ForImport(result.Categories);
        if (!_dialogs.ShowSettingsCategoryDialog(dialog)) return;
        var categories = dialog.SelectedCategories;
        if (categories == SettingsCategory.None) return;

        int skipped = _settingsService.Import(Settings, result.Settings, categories);
        if (categories.HasFlag(SettingsCategory.SelectionAspect))
        {
            ShowStoredSelectionAspect();
            foreach (var document in Documents) document.RefitSelection(); // 比率を選び替えたときと同じく、選択範囲を合わせる
        }
        if (categories.HasFlag(SettingsCategory.FilterPresets)) FilterPanel.RefreshPresets();
        SaveSettingsQuietly();

        var status = Messages.M38_SettingsImported(categories, skipped);
        if (categories.HasFlag(SettingsCategory.Export) && result.Messages.Count > 0)
            status += Strings.Status_Separator + string.Join(Strings.Status_Separator, result.Messages);
        StatusMessage = status;
        _log.Write($"Settings imported: {categories} from {path}" + (skipped > 0 ? $" ({skipped} preset(s) skipped)" : ""));
    }

    /// <summary>
    /// 設定の比率（既定値に戻した「自由」・読み込んだもの）を、比率の選択欄に出す。縦横の向きとカスタムの幅・高さは、
    /// 起動したときと同じにしてから設定に合わせる。開いている画像の選択範囲は、ここでは合わせ直さない
    /// </summary>
    private void ShowStoredSelectionAspect()
    {
        _aspectPortrait = false;
        (_customAspectWidth, _customAspectHeight) = (1, 1);
        LoadSelectionAspect(Settings.SelectionAspect);
        OnPropertyChanged(nameof(SelectedAspect));
        OnPropertyChanged(nameof(IsCustomAspect));
        OnPropertyChanged(nameof(CustomAspectWidthText));
        OnPropertyChanged(nameof(CustomAspectHeightText));
        SwapAspectCommand.NotifyCanExecuteChanged();
    }

    // ---------------------------------------------------------------- 設定

    /// <summary>設定を保存する。失敗してもアプリは止めず、ログに書く</summary>
    public void SaveSettingsQuietly()
    {
        try
        {
            _settingsService.Save(Settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Settings save failed", ex);
        }
    }
}
