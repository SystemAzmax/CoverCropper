using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using WebDeza.Imaging.Filters;
using WebDeza.ViewModels;

namespace WebDeza.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        _vm.ExitRequested += (_, _) => Close();
        _vm.ArrangeWindowsRequested += OnArrangeWindowsRequested;
        _vm.ZoomRequested += OnZoomRequested;
        _vm.ZoomInputFocusRequested += OnZoomInputFocusRequested;
        _vm.WindowPlacementResetRequested += OnWindowPlacementResetRequested;
        _vm.FilterPanel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FilterPanelViewModel.SelectedFilter)) UpdateFilterInputsTemplate();
        };
        UpdateFilterInputsTemplate();
        BuildFilterMenu();
        WindowMenu.SubmenuClosed += OnWindowMenuClosed;
        RestorePlacement();
    }

    // ---------------------------------------------------------------- ドラッグ＆ドロップ（設計書 F-01）

    /// <summary>今のドラッグを受け入れるか（入ってきたときに 1 回だけ判定する。ドラッグ中にファイルを見に行かないため）</summary>
    private bool _dropAccepted;

    private static string[]? GetDroppedPaths(DragEventArgs e)
        => e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;

    private void OnPreviewDragEnter(object sender, DragEventArgs e)
    {
        _dropAccepted = _vm.CanAcceptDrop(GetDroppedPaths(e));
        UpdateDrag(e);
    }

    private void OnPreviewDragOver(object sender, DragEventArgs e) => UpdateDrag(e);

    /// <summary>受け入れるものを含むときはハイライトして Copy、それ以外は None（読み込み中は受け入れない）</summary>
    private void UpdateDrag(DragEventArgs e)
    {
        bool accept = _dropAccepted && !_vm.IsBusy;
        e.Effects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        DropHighlight.Visibility = accept ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnPreviewDragLeave(object sender, DragEventArgs e)
    {
        DropHighlight.Visibility = Visibility.Collapsed;
        e.Handled = true;
    }

    private async void OnPreviewDrop(object sender, DragEventArgs e)
    {
        DropHighlight.Visibility = Visibility.Collapsed;
        e.Handled = true;

        var paths = GetDroppedPaths(e);
        if (!_vm.CanAcceptDrop(paths)) return;

        Activate();
        await _vm.OpenPathsAsync(paths!);
    }

    // ---------------------------------------------------------------- キー入力（設計書 4.4・5.10-7）

    /// <summary>
    /// 修飾キーの無い（または Shift だけの）キーは、アクティブな画像の今の道具に先に渡し、使われなければ道具の切り替えにする。
    /// 入力欄などにフォーカスがあるときは渡さない。Ctrl つきのキーは InputBindings（メニューのキー）が受ける
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm.IsBusy) return;
        var key = e.Key;
        var modifiers = Keyboard.Modifiers;
        if (!KeyRouting.ShouldRouteToTools(key, modifiers, KeyRouting.IsInputControl(Keyboard.FocusedElement as DependencyObject)))
            return;

        if (_vm.ActiveDocument is { } document && Workspace.GetWindow(document) is { } window
            && window.Canvas.HandleToolKey(key, modifiers))
        {
            e.Handled = true;
            return;
        }

        if (KeyRouting.IsToolShortcut(modifiers) && _vm.SelectToolByShortcut(key))
            e.Handled = true;
    }

    // ---------------------------------------------------------------- 編集パネルの数値の入力欄

    /// <summary>Enter で入力した値を当てはめ、Esc で今の値に戻す（NumberInput。パラメーターの入力欄と共通）</summary>
    private void OnNumberInputKeyDown(object sender, KeyEventArgs e) => NumberInput.OnKeyDown(sender, e);

    /// <summary>キーボードでフォーカスが来たら、全体を選ぶ（打てば置き換わる）</summary>
    private void OnNumberInputGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        => NumberInput.OnGotKeyboardFocus(sender, e);

    // ---------------------------------------------------------------- メニュー［フィルター］（設計書 4.3・F-06）

    /// <summary>
    /// フィルターのショートカット（設計書 4.3）。フィルター（エンジン）には持たせず、ここで ID につなぐ。
    /// そのフィルターが登録されていなければ、何もしない
    /// </summary>
    private static readonly (string FilterId, Key Key, ModifierKeys Modifiers, string Text)[] FilterShortcuts =
    {
        (InvertFilter.FilterId, Key.I, ModifierKeys.Control, "Ctrl+I"),
    };

    /// <summary>
    /// メニュー［フィルター］を並べ直す（並べ方は FilterMenuLayout）。XAML の無効の項目（Tag がフィルターの ID）のうち、
    /// 登録されたフィルターと ID が合うものは、同じ位置でそのフィルターの項目に置き換える。
    /// 利用者が挙げたものに無いフィルターは先頭に登録順に並べ、まだ無いフィルターの無効の項目はそのまま残す。
    /// パラメーターのあるフィルター（「モザイク…」）は編集パネルで選ぶコマンドに、無いフィルター（「ネガポジ反転」）は
    /// すぐにかけるコマンドにつなぐ。ショートカットのあるフィルターは、キーもここでつなぐ
    /// </summary>
    private void BuildFilterMenu()
    {
        var placeholders = FilterMenu.Items.Cast<MenuItem>().ToList();
        var byId = placeholders.ToDictionary(item => (string)item.Tag);
        var entries = FilterMenuLayout.Arrange(placeholders.Select(item => (string)item.Tag).ToList(), _vm.Filters);

        FilterMenu.Items.Clear();
        foreach (var entry in entries)
            FilterMenu.Items.Add(entry.Filter is { } filter ? CreateFilterMenuItem(filter) : byId[entry.PlaceholderId!]);
    }

    private MenuItem CreateFilterMenuItem(IImageFilter filter)
    {
        bool hasParameters = filter.Parameters.Count > 0;
        ICommand command = hasParameters ? _vm.SelectFilterCommand : _vm.ApplyFilterCommand;
        var item = new MenuItem
        {
            Header = FilterMenuHeader(filter.DisplayName, hasParameters),
            Command = command,
            CommandParameter = filter,
        };

        foreach (var shortcut in FilterShortcuts.Where(s => s.FilterId == filter.Id))
        {
            item.InputGestureText = shortcut.Text;
            InputBindings.Add(new KeyBinding(command, shortcut.Key, shortcut.Modifiers) { CommandParameter = filter });
        }
        return item;
    }

    /// <summary>
    /// メニュー［フィルター］の項目の文字。パラメーターのあるフィルターは「ぼかし…」、無いフィルターは「ネガポジ反転」（すぐにかかるので「…」を付けない）。
    /// 「_」はアクセスキーの印と見なされないように「__」にする
    /// </summary>
    public static string FilterMenuHeader(string displayName, bool hasParameters = true)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        string text = displayName.Replace("_", "__");
        return hasParameters ? text + "…" : text;
    }

    // ---------------------------------------------------------------- 編集パネルの「フィルター」の入力欄

    /// <summary>
    /// フィルターの入力欄のテンプレートを決める（設計書 5.6）: フィルターの Id をキーにした DataTemplate がリソースにあればそれを、
    /// 無ければ、パラメーターの記述から自動で作るものを使う
    /// </summary>
    private void UpdateFilterInputsTemplate()
    {
        var custom = _vm.FilterPanel.SelectedFilter is { } filter ? TryFindResource(filter.Id) as DataTemplate : null;
        FilterInputs.ContentTemplate = custom ?? (DataTemplate)FilterSection.FindResource("FilterParametersTemplate");
    }

    // ---------------------------------------------------------------- ズーム（メニュー［表示］・ステータスバー）

    /// <summary>メニュー・ステータスバーのズームは、アクティブな画像の子ウィンドウのキャンバスに伝える（設計書 5.6）</summary>
    private void OnZoomRequested(object? sender, ZoomRequest request)
    {
        if (_vm.ActiveDocument is { } document && Workspace.GetWindow(document) is { } window)
            window.Canvas.Zoom(request);
    }

    /// <summary>［表示］→［表示サイズ…］: ステータスバーの倍率の入力欄にフォーカスを移し、数字を選ぶ（打てば置き換わる。実装計画書 23-2）</summary>
    private void OnZoomInputFocusRequested(object? sender, EventArgs e)
    {
        Keyboard.Focus(ZoomInput);
        ZoomInput.SelectAll();
    }

    // ---------------------------------------------------------------- メニュー［ウィンドウ］

    private void OnArrangeWindowsRequested(object? sender, WindowArrangement arrangement)
    {
        if (arrangement == WindowArrangement.Cascade) Workspace.Cascade();
        else Workspace.Tile();
    }

    /// <summary>メニュー［ウィンドウ］を開いたら、区切りの後に、開いている画像の一覧（開いた順。アクティブな画像に印）を作る</summary>
    private void OnWindowMenuOpened(object sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, WindowMenu)) return;

        RemoveWindowListItems();
        WindowListSeparator.Visibility = _vm.Documents.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < _vm.Documents.Count; i++)
        {
            var document = _vm.Documents[i];
            // Fluent テーマは、IsCheckable の項目にだけチェックの欄を出す（選ぶとメニューは閉じ、次に開くときに作り直す）
            WindowMenu.Items.Add(new MenuItem
            {
                Header = WindowListHeader(i, document.FileName),
                IsCheckable = true,
                IsChecked = document.IsActive,
                FontWeight = document.IsActive ? FontWeights.Bold : FontWeights.Normal, // 印に加えて、太字でも見分けられるように
                Command = _vm.ActivateDocumentCommand,
                CommandParameter = document,
            });
        }
    }

    /// <summary>メニューを閉じたら一覧を外す（閉じた画像への参照を残さないため。設計書 5.10-11）</summary>
    private void OnWindowMenuClosed(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, WindowMenu)) RemoveWindowListItems();
    }

    private void RemoveWindowListItems()
    {
        int start = WindowMenu.Items.IndexOf(WindowListSeparator) + 1;
        while (WindowMenu.Items.Count > start) WindowMenu.Items.RemoveAt(start);
    }

    /// <summary>
    /// 一覧の項目の文字: 「1: photo.jpg」（数字で始まるファイル名でも番号と見分けられるように、コロンで区切る）。
    /// 1〜9 番目は、その数字がアクセスキーになる。
    /// ファイル名の「_」は、アクセスキーの印と見なされないように「__」にする
    /// </summary>
    /// <param name="index">開いた順の番号（0 から）</param>
    /// <param name="fileName">ファイル名</param>
    public static string WindowListHeader(int index, string fileName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(fileName);
        int number = index + 1;
        string name = fileName.Replace("_", "__");
        return number <= 9 ? $"_{number}: {name}" : $"{number}: {name}";
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 読み込み中・書き出し中は待機カーソル（設計書 4.2）
        if (e.PropertyName == nameof(MainViewModel.IsBusy))
            Mouse.OverrideCursor = _vm.IsBusy ? Cursors.Wait : null;
    }

    // ---------------------------------------------------------------- ウィンドウの位置の保存・復元

    private void RestorePlacement()
    {
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (WindowPlacement.GetRestoreBounds(_vm.Settings, screen, MinWidth, MinHeight) is not { } bounds)
            return;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;
        if (_vm.Settings.WindowMaximized) WindowState = WindowState.Maximized;
    }

    /// <summary>
    /// 設定の「ウィンドウの位置と大きさ」を既定値に戻した（設計書 F-17）: 最大化を解き、既定の大きさ（作業領域に収まらなければ縮める）で、
    /// 今のモニターの中央に置く。次に終了するときは、この位置と大きさを設定に書く
    /// </summary>
    private void OnWindowPlacementResetRequested(object? sender, EventArgs e)
    {
        WindowState = WindowState.Normal;
        var workArea = MonitorWorkArea.Get(this) ?? SystemParameters.WorkArea;
        var bounds = WindowPlacement.GetDefaultBounds(workArea, MinWidth, MinHeight);
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;
    }

    /// <summary>
    /// 終了（メニュー［終了］・［×］・Alt+F4。設計書 F-13）: 保存していない編集があれば M17 で確認し、
    /// ［いいえ］ならやめる。終了するときは、ウィンドウの位置などを設定に保存する
    /// </summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (!_vm.ConfirmExit())
        {
            e.Cancel = true;
            return;
        }

        var normal = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        WindowPlacement.Save(_vm.Settings, WindowState, normal);
        _vm.SaveSettingsQuietly();
    }
}
