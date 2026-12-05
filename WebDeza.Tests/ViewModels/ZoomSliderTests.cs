using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>ステータスバーの倍率のスライダーの換算（設計書 F-03。V56。実装計画書 23-1・Q24 ③）</summary>
public class ZoomSliderTests
{
    [Theory]
    [InlineData(10.0, 3200.0)]
    [InlineData(6.25, 3200.0)]
    [InlineData(0.8, 3200.0)]
    public void Ends_AreRangeEnds(double min, double max)
    {
        Assert.Equal(0, ZoomSlider.ToPosition(min, min, max));
        Assert.Equal(1, ZoomSlider.ToPosition(max, min, max));
        Assert.Equal(min, ZoomSlider.ToPercent(0, min, max));
        Assert.Equal(max, ZoomSlider.ToPercent(1, min, max));
    }

    [Theory]
    [InlineData(10.0)]
    [InlineData(37.0)]
    [InlineData(100.0)]
    [InlineData(156.25)]
    [InlineData(1234.5)]
    public void RoundTrip_IsSamePercent(double percent)
    {
        double position = ZoomSlider.ToPosition(percent, 10, 3200);

        Assert.InRange(position, 0, 1);
        Assert.Equal(percent, ZoomSlider.ToPercent(position, 10, 3200), 9);
    }

    [Fact]
    public void Scale_IsLogarithmic()
    {
        // 同じ幅を動かすと、同じ割合で倍率が変わる（10%〜1000% なら、100% がちょうど真ん中）
        Assert.Equal(0.5, ZoomSlider.ToPosition(100, 10, 1000), 12);
        Assert.Equal(0.25, ZoomSlider.ToPosition(Math.Sqrt(10) * 10, 10, 1000), 12);
        double a = ZoomSlider.ToPercent(0.2, 10, 3200), b = ZoomSlider.ToPercent(0.3, 10, 3200), c = ZoomSlider.ToPercent(0.4, 10, 3200);
        Assert.Equal(b / a, c / b, 9);
    }

    [Fact]
    public void Position100Percent_IsWhereTickGoes()
    {
        // 100% の目盛りの位置（10%〜3200% なら、左から約 40%）
        double position = ZoomSlider.ToPosition(100, 10, 3200);

        Assert.Equal(Math.Log(10) / Math.Log(320), position, 12);
        Assert.Equal(100, ZoomSlider.ToPercent(position, 10, 3200), 9);
    }

    [Theory]
    [InlineData(5.0, 0.0)]       // 最小より小さい → 左端
    [InlineData(5000.0, 1.0)]    // 最大より大きい → 右端
    [InlineData(double.NaN, 0.0)]
    public void ToPosition_OutOfRange_IsEnd(double percent, double expected)
    {
        Assert.Equal(expected, ZoomSlider.ToPosition(percent, 10, 3200));
    }

    [Theory]
    [InlineData(-0.5, 10.0)]
    [InlineData(1.5, 3200.0)]
    [InlineData(double.NaN, 10.0)]
    public void ToPercent_OutOfRange_IsEnd(double position, double expected)
    {
        Assert.Equal(expected, ZoomSlider.ToPercent(position, 10, 3200));
    }

    [Theory]
    [InlineData(0.0, 0.0)]       // 画像が無い（範囲が不明）
    [InlineData(3200.0, 3200.0)] // 範囲の幅が無い
    [InlineData(3200.0, 10.0)]   // 最大が最小より小さい
    public void NoRange_IsLeftEndAndMin(double min, double max)
    {
        Assert.Equal(0, ZoomSlider.ToPosition(100, min, max));
        Assert.Equal(min, ZoomSlider.ToPercent(0.5, min, max));
    }
}
