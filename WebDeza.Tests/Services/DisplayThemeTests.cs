using System.Windows;
using WebDeza.Services;

namespace WebDeza.Tests.Services;

/// <summary>画面のテーマの決め方（設計書 F-12・V59。実装計画書 25-1・Q26）</summary>
public class DisplayThemeTests
{
    [Theory]
    [InlineData("dark", "dark")]
    [InlineData("light", "light")]
    [InlineData("system", "system")]
    public void Resolve_WithSetting_UsesSetting(string setting, string expected)
    {
        Assert.Equal(expected, DisplayTheme.Resolve(setting));
    }

    [Theory]
    [InlineData(null)]                          // 設定が無ければダーク（Q26 ②）
    [InlineData("")]
    [InlineData("blue")]                        // 知らない値もダーク
    [InlineData("Dark")]
    [InlineData("LIGHT")]
    [InlineData(" system")]
    public void Resolve_NoOrUnknownSetting_IsDark(string? setting)
    {
        Assert.Equal(DisplayTheme.Dark, DisplayTheme.Resolve(setting));
    }

    [Theory]
    [InlineData("dark", "dark")]
    [InlineData("light", "light")]
    [InlineData("system", "system")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("Light", null)]
    [InlineData("auto", null)]
    public void Normalize_KeepsOnlyKnownValues(string? value, string? expected)
    {
        Assert.Equal(expected, DisplayTheme.Normalize(value));
    }

#pragma warning disable WPF0001 // ThemeMode は試験的な API
    [Fact]
    public void ToThemeMode_ReturnsThemeModeOfTheme()
    {
        Assert.Equal(ThemeMode.Dark, DisplayTheme.ToThemeMode(DisplayTheme.Dark));
        Assert.Equal(ThemeMode.Light, DisplayTheme.ToThemeMode(DisplayTheme.Light));
        Assert.Equal(ThemeMode.System, DisplayTheme.ToThemeMode(DisplayTheme.System));
    }
#pragma warning restore WPF0001

    [Theory]
    [InlineData("")]
    [InlineData("blue")]
    public void ToThemeMode_Unknown_Throws(string theme)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayTheme.ToThemeMode(theme));
    }

    [Fact]
    public void Apply_NullApplication_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => DisplayTheme.Apply(null!, DisplayTheme.Dark));
    }
}
