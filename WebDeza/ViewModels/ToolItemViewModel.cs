using CommunityToolkit.Mvvm.ComponentModel;
using WebDeza.Views.Canvas;

namespace WebDeza.ViewModels;

/// <summary>道具のボタン 1 つ（登録内容から作る。設計書 4.2）</summary>
public sealed partial class ToolItemViewModel : ObservableObject
{
    public ToolItemViewModel(ICanvasToolFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Factory = factory;
    }

    /// <summary>道具の種類</summary>
    public ICanvasToolFactory Factory { get; }

    /// <summary>道具の名前（例: 手のひら）</summary>
    public string DisplayName => Factory.DisplayName;

    /// <summary>道具のキーの文字（例: H）</summary>
    public string ShortcutText => Factory.Shortcut.ToString();

    /// <summary>ボタンに出すアイコン（Segoe Fluent Icons の文字）。登録で省いた道具は null</summary>
    public string? IconGlyph => string.IsNullOrEmpty(Factory.IconGlyph) ? null : Factory.IconGlyph;

    /// <summary>ボタンにアイコンを出すか（出さない道具は、キーの文字を出す）</summary>
    public bool HasIcon => IconGlyph is not null;

    /// <summary>ボタンの中身: アイコン。無ければ道具のキーの文字（設計書 4.2）</summary>
    public string ButtonContent => IconGlyph ?? ShortcutText;

    /// <summary>ツールチップ（例: 手のひら (H)）</summary>
    public string ToolTip => $"{DisplayName} ({ShortcutText})";

    /// <summary>今の道具か</summary>
    [ObservableProperty]
    private bool _isSelected;
}
