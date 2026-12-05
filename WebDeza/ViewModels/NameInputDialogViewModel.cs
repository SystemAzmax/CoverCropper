using CommunityToolkit.Mvvm.ComponentModel;
using WebDeza.Models;
using WebDeza.Resources;

namespace WebDeza.ViewModels;

/// <summary>
/// 名前を入れるダイアログ（設計書 F-17・4.6）。プリセットに名前を付けて保存するときに使う（22-3・22-4）。
/// 名前がプリセットの名前の規則（PresetName）に合わないと［OK］は無効。同じ名前があるかは、呼ぶ側が確かめる（M34）
/// </summary>
public sealed partial class NameInputDialogViewModel : ObservableObject
{
    /// <param name="title">ダイアログのタイトル</param>
    /// <param name="label">入力欄の項目名</param>
    /// <param name="initialName">最初に入れておく名前（無ければ空）</param>
    public NameInputDialogViewModel(string title, string label, string? initialName = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(label);
        Title = title;
        Label = label;
        _name = initialName ?? "";
    }

    public string Title { get; }

    public string Label { get; }

    /// <summary>入力欄の文字（打つたびに更新する）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AcceptedName), nameof(CanAccept), nameof(ErrorText))]
    private string _name;

    /// <summary>［OK］で使う名前（前後の空白を除いたもの）。規則に合わなければ null</summary>
    public string? AcceptedName => PresetName.Normalize(Name);

    /// <summary>［OK］を押せるか</summary>
    public bool CanAccept => AcceptedName is not null;

    /// <summary>
    /// 入力欄の下に出す理由。何も入れていないときは出さない（［OK］が無効なだけ）。
    /// 空白だけ・長すぎる・改行やタブを含むときに出す
    /// </summary>
    public string ErrorText => CanAccept || Name.Length == 0
        ? ""
        : WebDeza.Messages.Format(Strings.NameInput_Invalid, PresetName.MaxLength);
}
