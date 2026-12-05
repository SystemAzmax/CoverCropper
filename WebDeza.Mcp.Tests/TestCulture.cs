using System.Globalization;
using System.Runtime.CompilerServices;

namespace WebDeza.Mcp.Tests;

/// <summary>
/// テストの表示言語を日本語に固定する（実装計画書 21-1）。テストは日本語の文字列で判定するので、
/// Windows の表示言語が英語の PC や CI でも、リソースから日本語を出すようにする
/// </summary>
internal static class TestCulture
{
    /// <summary>
    /// 固定する前の表示言語（Windows の表示言語）。exe を起動するテストでは、MCP サーバーがこの言語でフィルターの名前などを返す
    /// （MCP サーバーは言語の設定を持たない。webDeza 設計書 5.12）
    /// </summary>
    public static CultureInfo SystemUICulture { get; private set; } = CultureInfo.InvariantCulture;

    /// <summary>Windows の表示言語が日本語なら <paramref name="japanese"/>、それ以外は <paramref name="english"/></summary>
    public static string BySystemLanguage(string japanese, string english)
        => SystemUICulture.TwoLetterISOLanguageName == "ja" ? japanese : english;

#pragma warning disable CA2255 // テストのプロジェクトなので、読み込まれたときに 1 回だけ行う
    [ModuleInitializer]
    internal static void Initialize()
#pragma warning restore CA2255
    {
        SystemUICulture = CultureInfo.CurrentUICulture;
        var culture = CultureInfo.GetCultureInfo("ja-JP");
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
