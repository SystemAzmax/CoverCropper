using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WebDeza.ViewModels;

namespace WebDeza.Views.Dialogs;

/// <summary>
/// 設定の項目のまとまりを選ぶダイアログ（設計書 F-17・4.6）。開いたら最初のチェックボックスにフォーカスを置く。
/// 押すボタン（［既定値に戻す］など）は、1 つ以上選んだときだけ押せる。Esc でキャンセル
/// </summary>
public partial class SettingsCategoryDialog : Window
{
    public SettingsCategoryDialog(SettingsCategoryDialogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private SettingsCategoryDialogViewModel ViewModel => (SettingsCategoryDialogViewModel)DataContext;

    /// <summary>最初のチェックボックスにフォーカスを置く（Space で選び、Tab で次へ進めるように）</summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (FindFirst<CheckBox>(CategoryList) is { } first) first.Focus();
    }

    private void OnAcceptClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CanAccept) DialogResult = true;
    }

    private static T? FindFirst<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (FindFirst<T>(child) is { } nested) return nested;
        }
        return null;
    }
}
