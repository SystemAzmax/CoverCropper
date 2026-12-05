using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WebDeza.Models;
using WebDeza.Resources;

namespace WebDeza.ViewModels;

/// <summary>
/// 設定の項目のまとまりを選ぶダイアログ（設計書 F-17・4.6）。まとまりごとのチェックボックス。
/// 既定値に戻すときは最初はすべてオフ、読み込むときはファイルにあるまとまりをすべてオンにして出す。
/// 1 つも選ばないと、押すボタン（［既定値に戻す］など）は無効。
/// タイトル・説明・押すボタンの文字を変えて、既定値に戻す（22-1）と読み込み（22-5）の両方で使う
/// </summary>
public sealed partial class SettingsCategoryDialogViewModel : ObservableObject
{
    /// <param name="title">ダイアログのタイトル</param>
    /// <param name="description">チェックボックスの上に出す説明</param>
    /// <param name="acceptText">押すボタンの文字</param>
    /// <param name="categories">並べるまとまり（この順に並べる）</param>
    /// <param name="describe">まとまりの説明（null なら <see cref="SettingsCategories.Description"/>。既定値に戻すときのもの）</param>
    /// <param name="isChecked">最初にチェックを付けておくか</param>
    public SettingsCategoryDialogViewModel(string title, string description, string acceptText, IEnumerable<SettingsCategory> categories,
        Func<SettingsCategory, string>? describe = null, bool isChecked = false)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(acceptText);
        ArgumentNullException.ThrowIfNull(categories);
        Title = title;
        Description = description;
        AcceptText = acceptText;
        describe ??= SettingsCategories.Description;
        Items = categories.Select(c => new SettingsCategoryItemViewModel(c, describe(c)) { IsChecked = isChecked }).ToList();
        foreach (var item in Items) item.PropertyChanged += OnItemPropertyChanged;
    }

    /// <summary>既定値に戻すときのダイアログ（すべてのまとまりを並べる）</summary>
    public static SettingsCategoryDialogViewModel ForReset()
        => new(Strings.SettingsReset_Title, Strings.SettingsReset_Description, Strings.SettingsReset_Accept, SettingsCategories.All);

    /// <summary>
    /// 読み込むときのダイアログ（ファイルにあるまとまりだけを並べ、最初はすべてオン。説明は読み込んだらどうなるか）。
    /// 書き出し・読み込みで扱わないまとまりは並べない
    /// </summary>
    /// <param name="available">ファイルにあるまとまり</param>
    public static SettingsCategoryDialogViewModel ForImport(SettingsCategory available)
        => new(Strings.SettingsImport_Title, Strings.SettingsImport_Description, Strings.SettingsImport_Accept,
            SettingsCategories.Split(available & SettingsCategories.Transferable), SettingsCategories.ImportDescription, isChecked: true);

    public string Title { get; }

    public string Description { get; }

    public string AcceptText { get; }

    /// <summary>まとまりのチェックボックス</summary>
    public IReadOnlyList<SettingsCategoryItemViewModel> Items { get; }

    /// <summary>チェックしたまとまり（無ければ None）</summary>
    public SettingsCategory SelectedCategories
        => Items.Where(i => i.IsChecked).Aggregate(SettingsCategory.None, (all, i) => all | i.Category);

    /// <summary>押すボタンを押せるか（1 つ以上選んでいる）</summary>
    public bool CanAccept => SelectedCategories != SettingsCategory.None;

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsCategoryItemViewModel.IsChecked)) return;
        OnPropertyChanged(nameof(SelectedCategories));
        OnPropertyChanged(nameof(CanAccept));
    }
}

/// <summary>ダイアログのまとまりの 1 行（チェックボックスと、入る項目の説明）</summary>
public sealed partial class SettingsCategoryItemViewModel : ObservableObject
{
    /// <param name="category">まとまり</param>
    /// <param name="description">入る項目の説明（null なら、既定値に戻すときのもの）</param>
    public SettingsCategoryItemViewModel(SettingsCategory category, string? description = null)
    {
        Category = category;
        Name = SettingsCategories.Name(category);
        Description = description ?? SettingsCategories.Description(category);
    }

    public SettingsCategory Category { get; }

    public string Name { get; }

    public string Description { get; }

    [ObservableProperty]
    private bool _isChecked;
}
