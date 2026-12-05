using System.Globalization;

namespace WebDeza.Services;

/// <summary>
/// 表示の言語（設計書 F-16）。日本語と英語の 2 つで、起動の最初に 1 回だけ決める（起動中は変えない）。
/// </summary>
/// <remarks>
/// 設定（<see cref="Models.AppSettings.Language"/>）に言語があればそれを使い、無ければ Windows の表示言語が日本語のとき日本語、
/// それ以外は英語にする（既定の言語は英語）。数値と日付の書き方（CurrentCulture）は変えない。
/// </remarks>
public static class DisplayLanguage
{
    /// <summary>日本語（設定に書く値）</summary>
    public const string Japanese = "ja";

    /// <summary>英語（設定に書く値。既定の言語）</summary>
    public const string English = "en";

    /// <summary>設定の値として使えるならそのまま、知らない値（大文字や "ja-JP" も含む）と無い値は null（Windows の表示言語に合わせる）</summary>
    public static string? Normalize(string? language) => language is Japanese or English ? language : null;

    /// <summary>
    /// 使う言語を決める。設定に言語があればそれ、無ければ Windows の表示言語（<paramref name="systemCulture"/>）が日本語なら日本語、
    /// それ以外は英語
    /// </summary>
    /// <param name="setting">設定の値（検証の前の値でもよい）</param>
    /// <param name="systemCulture">Windows の表示言語（起動したときの CurrentUICulture）</param>
    public static string Resolve(string? setting, CultureInfo systemCulture)
    {
        ArgumentNullException.ThrowIfNull(systemCulture);
        return Normalize(setting) ?? FromCulture(systemCulture);
    }

    /// <summary>表示言語のカルチャーが、どちらの言語に当たるか（日本語でなければ英語）</summary>
    public static string FromCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return culture.TwoLetterISOLanguageName == Japanese ? Japanese : English;
    }

    /// <summary>言語に当たるカルチャー（日本語は ja-JP、英語は en-US）</summary>
    public static CultureInfo ToCulture(string language) => language switch
    {
        Japanese => CultureInfo.GetCultureInfo("ja-JP"),
        English => CultureInfo.GetCultureInfo("en-US"),
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "知らない言語です"),
    };

    /// <summary>
    /// 表示言語にする: 今のスレッドと、これから作るスレッドの CurrentUICulture を言語のカルチャーにする。
    /// リソース（Resources\Strings.resx）と、表示言語で決めるもの（アプリ名・使い方ガイドの URL）は、これに従う
    /// </summary>
    public static void Apply(string language)
    {
        var culture = ToCulture(language);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
