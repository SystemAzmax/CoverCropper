using System.Windows;

namespace WebDeza.Services;

/// <summary>
/// 画面のテーマ（明暗。設計書 F-12）。ダーク・ライト・Windows の設定に合わせる、の 3 つで、既定はダーク。
/// 起動したときに当て、メニュー［表示］→［テーマ］で選ぶと、その場で切り替える
/// </summary>
/// <remarks>
/// 設定（<see cref="Models.AppSettings.Theme"/>）の値と WPF の <see cref="ThemeMode"/>（Fluent テーマ）の対応をここにまとめる。
/// <see cref="ThemeMode"/> は試験的な API（WPF0001）なので、警告はそれを使う所だけで抑える
/// </remarks>
public static class DisplayTheme
{
    /// <summary>ダーク（設定に書く値。既定のテーマ）</summary>
    public const string Dark = "dark";

    /// <summary>ライト（設定に書く値）</summary>
    public const string Light = "light";

    /// <summary>Windows の設定（アプリのモード）に合わせる（設定に書く値）</summary>
    public const string System = "system";

    /// <summary>設定の値として使えるならそのまま、知らない値（大文字も含む）と無い値は null（既定のダーク）</summary>
    public static string? Normalize(string? theme) => theme is Dark or Light or System ? theme : null;

    /// <summary>使うテーマを決める。設定の値が使えるならそれ、無い・知らない値ならダーク</summary>
    /// <param name="setting">設定の値（検証の前の値でもよい）</param>
    public static string Resolve(string? setting) => Normalize(setting) ?? Dark;

#pragma warning disable WPF0001 // ThemeMode は試験的な API（.NET 9 から。Fluent テーマの明暗を切り替える）
    /// <summary>テーマに当たる WPF の ThemeMode（ダークは Dark、ライトは Light、Windows の設定に合わせるは System）</summary>
    public static ThemeMode ToThemeMode(string theme) => theme switch
    {
        Dark => ThemeMode.Dark,
        Light => ThemeMode.Light,
        System => ThemeMode.System,
        _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "知らないテーマです"),
    };

    /// <summary>
    /// アプリのテーマにする（<see cref="Application.ThemeMode"/> を変える）。Fluent テーマの辞書が差し替わり、
    /// 開いているウィンドウも、DynamicResource で色を取る所はその場で変わる
    /// </summary>
    public static void Apply(Application application, string theme)
    {
        ArgumentNullException.ThrowIfNull(application);
        application.ThemeMode = ToThemeMode(theme);
    }
#pragma warning restore WPF0001
}
