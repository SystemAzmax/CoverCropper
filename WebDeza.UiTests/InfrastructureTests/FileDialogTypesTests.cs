using WebDeza.UiTests.Infrastructure;

namespace WebDeza.UiTests.InfrastructureTests;

/// <summary>ファイルのダイアログの「種類」の項目の文字から、拡張子を取り出す（画面を動かさない）</summary>
public class FileDialogTypesTests
{
    [Fact]
    public void Parse_Whole_ReturnsAllPatterns()
    {
        var (patterns, truncated) = FileDialogTypes.Parse("HEIF (*.heic;*.heif)");

        Assert.Equal(new[] { "*.heic", "*.heif" }, patterns);
        Assert.False(truncated);
    }

    [Theory]
    [InlineData("画像ファイル (*.jpg;*.png;*.heic...)")] // 拡張子の切れ目で切られた（Windows 11 の表示はこの形）
    [InlineData("画像ファイル (*.jpg;*.png;*.he...)")]   // 拡張子の途中で切られた
    [InlineData("画像ファイル (*.jpg;*.png;*.he…)")]
    [InlineData("画像ファイル (*.jpg;*.png;*.he...")]    // 閉じ括弧も切られた
    public void Parse_Truncated_DropsLastPiece(string text)
    {
        var (patterns, truncated) = FileDialogTypes.Parse(text);

        Assert.Equal(new[] { "*.jpg", "*.png" }, patterns);
        Assert.True(truncated);
    }

    [Fact]
    public void Parse_AppendedList_ReadsFirstParenthesesOnly()
    {
        // 名前に拡張子を含む項目に、Windows がさらに一覧を付け足して、後ろが切られた場合
        var (patterns, truncated) = FileDialogTypes.Parse("JPEG (*.jpg;*.jpeg) (*.jpg;*.jp...)");

        Assert.Equal(new[] { "*.jpg", "*.jpeg" }, patterns);
        Assert.False(truncated);
    }

    [Fact]
    public void Parse_NoParentheses_IsEmpty()
    {
        var (patterns, truncated) = FileDialogTypes.Parse("画像ファイル");

        Assert.Empty(patterns);
        Assert.False(truncated);
    }
}
