using System.Windows;
using System.Windows.Threading;
using WebDeza.ViewModels;

namespace WebDeza.Views.Dialogs;

/// <summary>
/// 名前を入れるダイアログ（設計書 F-17・4.6）。開いたら入力欄の全体を選んだ状態にする（打てば置き換わる）。
/// Enter で OK（名前が規則に合うときだけ）、Esc でキャンセル
/// </summary>
public partial class NameInputDialog : Window
{
    public NameInputDialog(NameInputDialogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private NameInputDialogViewModel ViewModel => (NameInputDialogViewModel)DataContext;

    /// <summary>
    /// 入力欄にフォーカスを置き、全体を選ぶ。Loaded の時点で選んでも、ウィンドウが出来上がる途中で選択が外れるので、
    /// 入力を受け付ける段階まで遅らせる（画像サイズのダイアログと同じ）
    /// </summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        NameInput.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => NameInput.SelectAll());
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CanAccept) DialogResult = true;
    }
}
