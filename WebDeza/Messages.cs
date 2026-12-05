using System.Globalization;
using WebDeza.Models;
using WebDeza.Resources;

namespace WebDeza;

/// <summary>
/// 設計書 4.7 のメッセージ一覧（M03・M08・M10・M13・M18・M19・M22・M23 は欠番）。
/// 文は表示の言語のリソース（Resources/Strings.resx・Strings.ja.resx。キーは ID から始める）から出す（設計書 F-16）
/// </summary>
public static class Messages
{
    public static string M01_UnsupportedFormat => Strings.M01_UnsupportedFormat;
    public static string M02_LoadFailed(string detail) => Format(Strings.M02_LoadFailed, detail);
    public static string M04_Exported(string fileName, string size) => Format(Strings.M04_Exported, fileName, size);
    public static string M05_OutputFolderNotSet => Strings.M05_OutputFolderNotSet;
    public static string M06_OutputFolderNotFound(string path) => Format(Strings.M06_OutputFolderNotFound, path);
    public static string M07_ExportFailed(string detail) => Format(Strings.M07_ExportFailed, detail);

    public static string M09_Opened(int count, int unsupported)
        => unsupported > 0
            ? Format(Strings.M09_OpenedWithUnsupported, count, unsupported)
            : Format(Strings.M09_Opened, count);

    public static string M11_BatchFinished(int succeeded, int failed, string totalSize)
        => Format(Strings.M11_BatchFinished, succeeded, failed, totalSize);

    public static string M12_BatchCancelled(int succeeded) => Format(Strings.M12_BatchCancelled, succeeded);
    public static string M14_FolderHasNoImages => Strings.M14_FolderHasNoImages;
    public static string M15_OverLimit(int max, int notOpened) => Format(Strings.M15_OverLimit, max, notOpened);
    public static string M16_ConfirmClose(string fileName) => Format(Strings.M16_ConfirmClose, fileName);
    public static string M16_ConfirmCloseAll(int count) => Format(Strings.M16_ConfirmCloseAll, count);
    public static string M17_ConfirmExit => Strings.M17_ConfirmExit;
    public static string M20_SettingsLoadFailed => Strings.M20_SettingsLoadFailed;
    public static string M21_Requirement(string requirement) => Format(Strings.M21_Requirement, requirement);
    public static string M24_AlphaFlattened(string formatName) => Format(Strings.M24_AlphaFlattened, formatName);
    public static string M25_FormatNotFound(string formatId) => Format(Strings.M25_FormatNotFound, formatId);
    public static string M26_OverSizeLimit(string limit, string size) => Format(Strings.M26_OverSizeLimit, limit, size);
    public static string M27_CannotDecodeResult => Strings.M27_CannotDecodeResult;
    public static string M28_EditFailed(string detail) => Format(Strings.M28_EditFailed, detail);

    /// <summary>M30: ［ヘルプ］→［ライセンス情報］で、ライセンス表示のファイルを開けなかったとき（タイトル「ライセンス情報」。StoreReleaseKit の文）</summary>
    public static string M30_LicenseOpenFailed(string path, string detail) => Format(Strings.M30_LicenseOpenFailed, path, detail);

    /// <summary>M31: ［ヘルプ］→［使い方］で、使い方ガイドを開けなかったとき（タイトル「使い方」。StoreReleaseKit の文）</summary>
    public static string M31_UserGuideOpenFailed(string url, string detail) => Format(Strings.M31_UserGuideOpenFailed, url, detail);

    /// <summary>
    /// M32: メニュー［表示］→［言語 (Language)］で、今の画面と違う言語を選んだとき。
    /// 切り替えた先の言語によらず読めるように、日本語と英語の 2 行にする（今の画面の言語を先にする。設計書 F-16）
    /// </summary>
    public static string M32_LanguageChanged => Strings.M32_LanguageChanged;

    /// <summary>
    /// M33: ［ファイル］→［設定］→［既定値に戻す…］で戻した（ステータスバー）。戻したまとまりの名前を、ダイアログの並びの順に並べる（設計書 F-17）
    /// </summary>
    public static string M33_SettingsReset(SettingsCategory categories)
        => Format(Strings.M33_SettingsReset,
            string.Join(Strings.M33_ItemSeparator, SettingsCategories.Split(categories).Select(SettingsCategories.Name)));

    /// <summary>M34: プリセットを保存するときに、同じ名前のプリセットがある（上書きしてよいか確かめる。設計書 F-17）</summary>
    public static string M34_ConfirmOverwritePreset(string name) => Format(Strings.M34_ConfirmOverwritePreset, name);

    /// <summary>M35: プリセットを削除してよいか確かめる（設計書 F-17）</summary>
    public static string M35_ConfirmDeletePreset(string name) => Format(Strings.M35_ConfirmDeletePreset, name);

    /// <summary>M39: プリセットが上限の数あるときに、新しい名前で保存しようとした（設計書 F-17）</summary>
    public static string M39_TooManyPresets(int max) => Format(Strings.M39_TooManyPresets, max);

    /// <summary>M36: ［ファイル］→［設定］→［書き出し…］で、ファイルに書けなかった（詳細は例外のメッセージ。設計書 F-17）</summary>
    public static string M36_SettingsExportFailed(string detail) => Format(Strings.M36_SettingsExportFailed, detail);

    /// <summary>M37: ［読み込み…］で、webDeza の設定でない・壊れている・新しすぎる・読めないファイルを選んだ（設計書 F-17）</summary>
    public static string M37_SettingsImportFailed(string detail) => Format(Strings.M37_SettingsImportFailed, detail);

    /// <summary>
    /// M38: 設定を読み込んだ（ステータスバー）。読み込んだまとまりの名前を、ダイアログの並びの順に並べる。
    /// プリセットが上限を超えて読み込まなかった分があれば、その数を続ける（設計書 F-17）
    /// </summary>
    public static string M38_SettingsImported(SettingsCategory categories, int skippedPresets = 0)
    {
        var text = Format(Strings.M38_SettingsImported,
            string.Join(Strings.M33_ItemSeparator, SettingsCategories.Split(categories).Select(SettingsCategories.Name)));
        return skippedPresets > 0
            ? text + Strings.Status_Separator + Format(Strings.M38_PresetsSkipped, PresetName.MaxCount, skippedPresets)
            : text;
    }

    /// <summary>M40: 設定を書き出した（ステータスバー。ファイル名を出す。設計書 F-17）</summary>
    public static string M40_SettingsExported(string fileName) => Format(Strings.M40_SettingsExported, fileName);

    /// <summary>M29: 開けなかった画像（1 行目に件数、続けてファイル名と理由を 1 行ずつ）</summary>
    public static string M29_OpenFailed(IReadOnlyList<(string FileName, string Reason)> failures)
    {
        ArgumentNullException.ThrowIfNull(failures);
        var lines = new List<string> { Format(Strings.M29_OpenFailed, failures.Count) };
        lines.AddRange(failures.Select(f => $"{f.FileName}: {f.Reason}"));
        return string.Join("\n", lines);
    }

    /// <summary>M02・M07・M28 の詳細に入れる、メモリが足りないときの文（CoverCropper と同じ）</summary>
    public static string OutOfMemory => Strings.Message_OutOfMemory;

    /// <summary>画像が無いときに、ワークスペースの中央に出す案内文（設計書 F-02）</summary>
    public static string Placeholder => Strings.Message_Placeholder;

    /// <summary>未処理の例外のときのダイアログ（CoverCropper と同じ文面）</summary>
    public static string UnexpectedError(string detail, string logFile) => Format(Strings.Message_UnexpectedError, detail, logFile);

    /// <summary>
    /// リソースの文に値を入れる。数値は今までの文字列補間と同じく CurrentCulture で書く（表示の言語では変えない。設計書 F-16）
    /// </summary>
    internal static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);
}
