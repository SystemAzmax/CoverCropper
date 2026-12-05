using WebDeza.Models;
using WebDeza.ViewModels;

namespace WebDeza.Tests.ViewModels;

/// <summary>設定の項目のまとまりを選ぶダイアログ（設計書 F-17・4.6。V51。実装計画書 22-1）</summary>
public class SettingsCategoryDialogViewModelTests
{
    [Fact]
    public void ForReset_ListsAllCategoriesInOrder_AllUnchecked()
    {
        var dialog = SettingsCategoryDialogViewModel.ForReset();

        Assert.Equal("既定値に戻す", dialog.Title);
        Assert.Equal("既定値に戻す", dialog.AcceptText);
        Assert.Contains("表示の言語は戻りません", dialog.Description);
        Assert.Equal(new[] { "ウィンドウの位置と大きさ", "出力先と「開く」のフォルダ", "保存の設定", "選択範囲の比率", "保存のプリセット", "フィルターのプリセット" },
            dialog.Items.Select(i => i.Name));
        Assert.Equal(SettingsCategories.All, dialog.Items.Select(i => i.Category));
        Assert.All(dialog.Items, i => Assert.False(string.IsNullOrWhiteSpace(i.Description)));
        Assert.All(dialog.Items, i => Assert.False(i.IsChecked));
        Assert.Equal(SettingsCategory.None, dialog.SelectedCategories);
        Assert.False(dialog.CanAccept); // 1 つも選ばないと押せない
    }

    [Fact]
    public void Checking_EnablesAccept_AndCombinesCategories()
    {
        var dialog = SettingsCategoryDialogViewModel.ForReset();
        var changed = new List<string?>();
        dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        dialog.Items[0].IsChecked = true;
        dialog.Items[2].IsChecked = true;

        Assert.True(dialog.CanAccept);
        Assert.Equal(SettingsCategory.Window | SettingsCategory.Export, dialog.SelectedCategories);
        Assert.Contains(nameof(SettingsCategoryDialogViewModel.CanAccept), changed);
        Assert.Contains(nameof(SettingsCategoryDialogViewModel.SelectedCategories), changed);

        dialog.Items[0].IsChecked = false;
        dialog.Items[2].IsChecked = false;

        Assert.False(dialog.CanAccept);
        Assert.Equal(SettingsCategory.None, dialog.SelectedCategories);
    }

    [Fact]
    public void Constructor_UsesGivenTextsAndCategories()
    {
        // 読み込み（22-5）でも、タイトル・説明・ボタンの文字を変えて使う
        var dialog = new SettingsCategoryDialogViewModel("t", "d", "a", [SettingsCategory.Export, SettingsCategory.Folders]);

        Assert.Equal(("t", "d", "a"), (dialog.Title, dialog.Description, dialog.AcceptText));
        Assert.Equal(new[] { SettingsCategory.Export, SettingsCategory.Folders }, dialog.Items.Select(i => i.Category));
    }

    [Fact]
    public void Split_ReturnsSingleCategoriesInDialogOrder()
    {
        Assert.Equal(new[] { SettingsCategory.Window, SettingsCategory.SelectionAspect },
            SettingsCategories.Split(SettingsCategory.SelectionAspect | SettingsCategory.Window));
        Assert.Empty(SettingsCategories.Split(SettingsCategory.None));
    }

    [Fact]
    public void M33_ListsResetCategoryNamesInOrder()
    {
        Assert.Equal("設定を既定値に戻しました: ウィンドウの位置と大きさ、選択範囲の比率",
            Messages.M33_SettingsReset(SettingsCategory.SelectionAspect | SettingsCategory.Window));
        Assert.Equal("設定を既定値に戻しました: 保存の設定", Messages.M33_SettingsReset(SettingsCategory.Export));
    }
}
