using System.Globalization;
using System.Runtime.CompilerServices;

namespace WebDeza.Imaging.Tests;

/// <summary>
/// テストの表示言語を日本語に固定する（実装計画書 21-1）。テストは日本語の文字列で判定するので、
/// Windows の表示言語が英語の PC や CI でも、リソースから日本語を出すようにする
/// </summary>
internal static class TestCulture
{
#pragma warning disable CA2255 // テストのプロジェクトなので、読み込まれたときに 1 回だけ行う
    [ModuleInitializer]
    internal static void Initialize()
#pragma warning restore CA2255
    {
        var culture = CultureInfo.GetCultureInfo("ja-JP");
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
