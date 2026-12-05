using System.Globalization;
using WebDeza.Services;

namespace WebDeza.Tests.Services;

/// <summary>表示の言語の決め方（設計書 F-16。実装計画書 21-1）</summary>
public class DisplayLanguageTests
{
    [Theory]
    [InlineData("ja-JP", "ja")]                 // 設定が無ければ、Windows の表示言語が日本語なら日本語
    [InlineData("ja", "ja")]
    [InlineData("en-US", "en")]                 // それ以外は英語（既定の言語）
    [InlineData("en-GB", "en")]
    [InlineData("fr-FR", "en")]
    [InlineData("zh-CN", "en")]
    [InlineData("", "en")]                      // インバリアント
    public void Resolve_NoSetting_FollowsSystemLanguage(string systemCulture, string expected)
    {
        Assert.Equal(expected, DisplayLanguage.Resolve(null, new CultureInfo(systemCulture)));
    }

    [Theory]
    [InlineData("ja", "en-US", "ja")]           // 設定があれば、Windows の表示言語によらずそれ
    [InlineData("ja", "fr-FR", "ja")]
    [InlineData("en", "ja-JP", "en")]
    [InlineData("en", "en-US", "en")]
    public void Resolve_WithSetting_UsesSetting(string setting, string systemCulture, string expected)
    {
        Assert.Equal(expected, DisplayLanguage.Resolve(setting, new CultureInfo(systemCulture)));
    }

    [Theory]
    [InlineData("fr", "ja-JP", "ja")]           // 知らない値は、設定が無いときと同じ
    [InlineData("JA", "en-US", "en")]
    [InlineData("ja-JP", "en-US", "en")]
    [InlineData("", "ja-JP", "ja")]
    public void Resolve_UnknownSetting_FollowsSystemLanguage(string setting, string systemCulture, string expected)
    {
        Assert.Equal(expected, DisplayLanguage.Resolve(setting, new CultureInfo(systemCulture)));
    }

    [Theory]
    [InlineData("ja", "ja")]
    [InlineData("en", "en")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("En", null)]
    [InlineData("en-US", null)]
    [InlineData("de", null)]
    public void Normalize_KeepsOnlyKnownValues(string? value, string? expected)
    {
        Assert.Equal(expected, DisplayLanguage.Normalize(value));
    }

    [Theory]
    [InlineData("ja", "ja-JP")]
    [InlineData("en", "en-US")]
    public void ToCulture_ReturnsCultureOfLanguage(string language, string expected)
    {
        Assert.Equal(expected, DisplayLanguage.ToCulture(language).Name);
    }

    [Fact]
    public void ToCulture_UnknownLanguage_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayLanguage.ToCulture("fr"));
    }
}

/// <summary>
/// <see cref="DisplayLanguage.Apply"/> はプロセス全体の既定の表示言語を変えるので、ほかのテストと並べて動かさない
/// </summary>
[CollectionDefinition(nameof(DisplayLanguageApplyCollection), DisableParallelization = true)]
public sealed class DisplayLanguageApplyCollection;

[Collection(nameof(DisplayLanguageApplyCollection))]
public class DisplayLanguageApplyTests
{
    [Fact]
    public void Apply_SetsUiCultureOnly_AndResourcesFollowIt()
    {
        // テストは ModuleInitializer で日本語に固定しているので、終わったら戻す
        var uiCulture = CultureInfo.CurrentUICulture;
        var defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture;
        var culture = CultureInfo.CurrentCulture;
        try
        {
            DisplayLanguage.Apply(DisplayLanguage.English);

            Assert.Equal("en-US", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("en-US", CultureInfo.DefaultThreadCurrentUICulture?.Name);
            Assert.Same(culture, CultureInfo.CurrentCulture);      // 数値と日付の書き方は変えない
            Assert.Equal("_Language", WebDeza.Resources.Strings.Menu_View_Language);
            Assert.Equal("https://github.com/SystemAzmax/webDeza/blob/main/docs/UserGuide.md", AppInfoProvider.UserGuideUrl);

            DisplayLanguage.Apply(DisplayLanguage.Japanese);

            Assert.Equal("ja-JP", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("言語 (Language)(_L)", WebDeza.Resources.Strings.Menu_View_Language);
            Assert.Equal("https://github.com/SystemAzmax/webDeza/blob/main/docs/UserGuide_ja.md", AppInfoProvider.UserGuideUrl);
        }
        finally
        {
            CultureInfo.CurrentUICulture = uiCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultUiCulture;
        }
    }
}
