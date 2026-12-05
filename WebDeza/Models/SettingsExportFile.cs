namespace WebDeza.Models;

/// <summary>
/// 設定の書き出しのファイルの形（設計書 F-17。実装計画書 22-5）。先頭に、webDeza の設定であること（<see cref="Format"/>）と形の版
/// （<see cref="Version"/>）を書き、続けて書き出すまとまりの項目を、設定ファイル（<see cref="AppSettings"/>）と同じ名前で書く。
/// ウィンドウの位置と大きさ・保存のダイアログの大きさと比較のしかた・表示の言語は書かない（PC ごとのもの。Q23 ⑤）
/// </summary>
public sealed class SettingsExportFile
{
    /// <summary>webDeza の設定のファイルであることを示す値</summary>
    public const string FormatName = "webDeza-settings";

    /// <summary>今の形の版（読めるのはこの版まで）</summary>
    public const int CurrentVersion = 1;

    /// <summary>webDeza の設定のファイルであること（<see cref="FormatName"/>）</summary>
    public string Format { get; set; } = FormatName;

    /// <summary>形の版</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>出力先フォルダ（「出力先と「開く」のフォルダ」）</summary>
    public string? OutputFolder { get; set; }

    /// <summary>前回「開く」で使ったフォルダ（「出力先と「開く」のフォルダ」）</summary>
    public string? LastOpenFolder { get; set; }

    /// <summary>保存の設定</summary>
    public ExportSettingsData? Export { get; set; }

    /// <summary>選択範囲の比率</summary>
    public SelectionAspectData? SelectionAspect { get; set; }

    /// <summary>保存のプリセット</summary>
    public List<ExportPresetData>? ExportPresets { get; set; }

    /// <summary>フィルターのプリセット</summary>
    public List<FilterPresetData>? FilterPresets { get; set; }
}
