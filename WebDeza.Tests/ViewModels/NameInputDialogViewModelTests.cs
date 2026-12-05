using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>名前を入れるダイアログ（設計書 F-17・4.6。V52。実装計画書 22-2）</summary>
public class NameInputDialogViewModelTests
{
    private const string Invalid = "名前は 1〜50 文字で、改行やタブを含めずに入力してください。";

    [Fact]
    public void Constructor_UsesGivenTexts()
    {
        var dialog = new NameInputDialogViewModel("プリセットを保存", "名前", "Web 用");

        Assert.Equal(("プリセットを保存", "名前", "Web 用"), (dialog.Title, dialog.Label, dialog.Name));
        Assert.True(dialog.CanAccept);
        Assert.Equal("Web 用", dialog.AcceptedName);
        Assert.Equal("", dialog.ErrorText);
    }

    [Fact]
    public void Empty_CannotAccept_WithoutError()
    {
        // 何も入れていないときは［OK］が無効なだけで、理由は出さない
        var dialog = new NameInputDialogViewModel("t", "l");

        Assert.Equal("", dialog.Name);
        Assert.False(dialog.CanAccept);
        Assert.Null(dialog.AcceptedName);
        Assert.Equal("", dialog.ErrorText);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("a\tb")]
    [InlineData("123456789012345678901234567890123456789012345678901")] // 51 文字
    public void InvalidName_CannotAccept_ShowsReason(string name)
    {
        var dialog = new NameInputDialogViewModel("t", "l") { Name = name };

        Assert.False(dialog.CanAccept);
        Assert.Null(dialog.AcceptedName);
        Assert.Equal(Invalid, dialog.ErrorText);
    }

    [Fact]
    public void Typing_UpdatesAcceptAndReason()
    {
        var dialog = new NameInputDialogViewModel("t", "l");
        var changed = new List<string?>();
        dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        dialog.Name = "  強め  ";

        Assert.True(dialog.CanAccept);
        Assert.Equal("強め", dialog.AcceptedName); // 前後の空白は除く
        Assert.Contains(nameof(NameInputDialogViewModel.CanAccept), changed);
        Assert.Contains(nameof(NameInputDialogViewModel.AcceptedName), changed);
        Assert.Contains(nameof(NameInputDialogViewModel.ErrorText), changed);

        dialog.Name = new string('a', 51);
        Assert.False(dialog.CanAccept);
        Assert.Equal(Invalid, dialog.ErrorText);
    }
}
