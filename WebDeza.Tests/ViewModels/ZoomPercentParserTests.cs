using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>ステータスバーの倍率の入力欄の読み取り（設計書 F-03。V56。実装計画書 23-1・Q24 ④）</summary>
public class ZoomPercentParserTests
{
    private const double Min = 6.25;
    private const double Max = 3200;

    [Theory]
    [InlineData("150", 150.0)]
    [InlineData("150%", 150.0)]
    [InlineData(" 150 % ", 150.0)]
    [InlineData("6.5", 6.5)]
    [InlineData("6.5%", 6.5)]
    [InlineData("100", 100.0)]
    [InlineData("+200", 200.0)]
    public void Number_IsPercent(string text, double expected)
    {
        Assert.True(ZoomPercentParser.TryParse(text, Min, Max, out double percent));
        Assert.Equal(expected, percent, 12);
    }

    [Theory]
    [InlineData("１５０", 150.0)]     // 全角の数字
    [InlineData("１５０％", 150.0)]   // 全角の「％」
    [InlineData("６．５", 6.5)]       // 全角の小数点
    [InlineData("　２００　", 200.0)] // 全角の空白
    public void FullWidth_IsRead(string text, double expected)
    {
        Assert.True(ZoomPercentParser.TryParse(text, Min, Max, out double percent));
        Assert.Equal(expected, percent, 12);
    }

    [Theory]
    [InlineData("5000", Max)]   // 3200 を超える → 最大
    [InlineData("3", Min)]      // 最小より小さい → 最小
    [InlineData("0", Min)]      // 0 以下も範囲に収める
    [InlineData("-50", Min)]
    [InlineData("－５０", Min)]  // 全角のマイナス
    public void OutOfRange_IsClamped(string text, double expected)
    {
        Assert.True(ZoomPercentParser.TryParse(text, Min, Max, out double percent));
        Assert.Equal(expected, percent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("%")]
    [InlineData("abc")]
    [InlineData("150x")]
    [InlineData("1,500")]    // 桁区切りは読まない
    [InlineData("1e3")]      // 指数は読まない
    [InlineData("50%%")]
    [InlineData("Infinity")]
    [InlineData("NaN")]
    public void NotNumber_IsFalse(string? text)
    {
        Assert.False(ZoomPercentParser.TryParse(text, Min, Max, out double percent));
        Assert.Equal(0, percent);
    }

    [Fact]
    public void MaxLessThanMin_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ZoomPercentParser.TryParse("100", 3200, 10, out _));
    }
}
