using WebDeza.Resources;

namespace WebDeza.Models;

/// <summary>
/// 設定の項目のまとまり（設計書 F-17）。既定値に戻すとき（と、22-5 の読み込み）に、利用者がまとまりごとに選ぶ。
/// 表示の言語はどのまとまりにも入れない（戻さない。Q22 ④）
/// </summary>
[Flags]
public enum SettingsCategory
{
    None = 0,

    /// <summary>メインウィンドウの位置・大きさ・最大化と、保存のダイアログの大きさ・比較のしかた</summary>
    Window = 1 << 0,

    /// <summary>出力先フォルダと、前回「開く」で使ったフォルダ</summary>
    Folders = 1 << 1,

    /// <summary>保存の設定（形式・形式ごとのオプション・品質の決め方と上限・背景色）</summary>
    Export = 1 << 2,

    /// <summary>選択範囲の比率</summary>
    SelectionAspect = 1 << 3,

    /// <summary>保存のプリセット（戻すと、すべて消える）</summary>
    ExportPresets = 1 << 4,

    /// <summary>フィルターのプリセット（戻すと、すべて消える）</summary>
    FilterPresets = 1 << 5,
}

/// <summary>設定の項目のまとまりの並びと、画面に出す名前</summary>
public static class SettingsCategories
{
    /// <summary>ダイアログに並べる順（M33 の名前もこの順に並べる）</summary>
    public static IReadOnlyList<SettingsCategory> All { get; } =
    [
        SettingsCategory.Window,
        SettingsCategory.Folders,
        SettingsCategory.Export,
        SettingsCategory.SelectionAspect,
        SettingsCategory.ExportPresets,
        SettingsCategory.FilterPresets,
    ];

    /// <summary>
    /// 書き出し・読み込みで扱うまとまり（ウィンドウの位置と大きさは PC ごとのものなので扱わない。Q23 ⑤。表示の言語も扱わない）
    /// </summary>
    public static SettingsCategory Transferable { get; } =
        SettingsCategory.Folders | SettingsCategory.Export | SettingsCategory.SelectionAspect
        | SettingsCategory.ExportPresets | SettingsCategory.FilterPresets;

    /// <summary>まとまりの名前（ダイアログのチェックボックスと M33）</summary>
    public static string Name(SettingsCategory category) => category switch
    {
        SettingsCategory.Window => Strings.SettingsCategory_Window,
        SettingsCategory.Folders => Strings.SettingsCategory_Folders,
        SettingsCategory.Export => Strings.SettingsCategory_Export,
        SettingsCategory.SelectionAspect => Strings.SettingsCategory_SelectionAspect,
        SettingsCategory.ExportPresets => Strings.SettingsCategory_ExportPresets,
        SettingsCategory.FilterPresets => Strings.SettingsCategory_FilterPresets,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "まとまりを 1 つだけ指定してください"),
    };

    /// <summary>まとまりに入る項目の説明（ダイアログのチェックボックスの下に出す）</summary>
    public static string Description(SettingsCategory category) => category switch
    {
        SettingsCategory.Window => Strings.SettingsCategory_Window_Description,
        SettingsCategory.Folders => Strings.SettingsCategory_Folders_Description,
        SettingsCategory.Export => Strings.SettingsCategory_Export_Description,
        SettingsCategory.SelectionAspect => Strings.SettingsCategory_SelectionAspect_Description,
        SettingsCategory.ExportPresets => Strings.SettingsCategory_ExportPresets_Description,
        SettingsCategory.FilterPresets => Strings.SettingsCategory_FilterPresets_Description,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "まとまりを 1 つだけ指定してください"),
    };

    /// <summary>読み込むときの、まとまりに入る項目の説明（書き出し・読み込みで扱うまとまりだけ。読み込んだらどうなるかを書く）</summary>
    public static string ImportDescription(SettingsCategory category) => category switch
    {
        SettingsCategory.Folders => Strings.SettingsCategory_Folders_ImportDescription,
        SettingsCategory.Export => Strings.SettingsCategory_Export_ImportDescription,
        SettingsCategory.SelectionAspect => Strings.SettingsCategory_SelectionAspect_ImportDescription,
        SettingsCategory.ExportPresets => Strings.SettingsCategory_ExportPresets_ImportDescription,
        SettingsCategory.FilterPresets => Strings.SettingsCategory_FilterPresets_ImportDescription,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "書き出し・読み込みで扱うまとまりを 1 つだけ指定してください"),
    };

    /// <summary>選んだまとまりを、並びの順に 1 つずつにする</summary>
    public static IReadOnlyList<SettingsCategory> Split(SettingsCategory categories)
        => All.Where(c => categories.HasFlag(c)).ToList();
}
