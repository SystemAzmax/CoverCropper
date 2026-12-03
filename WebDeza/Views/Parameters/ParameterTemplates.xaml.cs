using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WebDeza.ViewModels;

namespace WebDeza.Views.Parameters;

/// <summary>パラメーターの入力欄のテンプレート（設計書 5.6）。スライダーのダブルクリック、入力欄のキー操作、色のパレットを受ける</summary>
public partial class ParameterTemplates : ResourceDictionary
{
    public ParameterTemplates() => InitializeComponent();

    /// <summary>スライダーを左ボタンでダブルクリックしたら、既定値に戻す（設計書 F-06）</summary>
    private void OnSliderMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (sender is FrameworkElement { DataContext: ParameterViewModel parameter })
        {
            parameter.ResetToDefault();
            e.Handled = true;
        }
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e) => NumberInput.OnKeyDown(sender, e);

    private void OnInputGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => NumberInput.OnGotKeyboardFocus(sender, e);

    /// <summary>パレットのボタン: 48 色のパレットを下に出す</summary>
    private void OnPaletteButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Popup popup }) popup.IsOpen = true;
    }

    /// <summary>パレットの色を選んだら（色はボタンのコマンドで当てはめる）、パレットを閉じる</summary>
    private void OnPaletteColorClick(object sender, RoutedEventArgs e)
    {
        if (FindPopup(sender as DependencyObject) is { } popup) popup.IsOpen = false;
    }

    /// <summary>［その他の色…］: パレットを閉じ、Windows の「色の設定」で選んだ色を当てはめる</summary>
    private void OnOtherColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ColorParameterViewModel parameter }) return;
        var popup = FindPopup((DependencyObject)sender);
        Window? owner = null;
        if (popup is not null)
        {
            popup.IsOpen = false;
            if (popup.PlacementTarget is { } target) owner = Window.GetWindow(target);
        }

        if (SystemColorDialog.Show(owner, parameter.ColorText) is { } color) parameter.Text = color;
    }

    /// <summary>パレットの中の要素から、パレットの Popup をたどる</summary>
    private static Popup? FindPopup(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is FrameworkElement { Parent: Popup popup }) return popup;
            element = VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
        }
        return null;
    }
}
