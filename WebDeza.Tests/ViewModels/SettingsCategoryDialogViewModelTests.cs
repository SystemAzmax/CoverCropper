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
        Assert.Contains("表示の言語とテーマは戻りません", dialog.Description); // テーマも戻さない（実装計画書 25-2。Q26 ④）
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
    public void ForImport_ListsOnlyTransferableCategoriesInFile_AllChecked()
    {
        // 読み込み（22-5）: ファイルにあるまとまりだけを並べ、最初はすべてオン。ウィンドウは扱わない。説明は読み込んだらどうなるか
        var dialog = SettingsCategoryDialogViewModel.ForImport(
            SettingsCategory.Window | SettingsCategory.FilterPresets | SettingsCategory.Folders | SettingsCategory.ExportPresets);

        Assert.Equal(("設定の読み込み", "読み込む"), (dialog.Title, dialog.AcceptText));
        Assert.Contains("選ばなかった項目は、今のままです", dialog.Description);
        Assert.Equal(new[] { SettingsCategory.Folders, SettingsCategory.ExportPresets, SettingsCategory.FilterPresets }, dialog.Items.Select(i => i.Category));
        Assert.All(dialog.Items, i => Assert.True(i.IsChecked));
        Assert.True(dialog.CanAccept);
        Assert.Equal(SettingsCategory.Folders | SettingsCategory.ExportPresets | SettingsCategory.FilterPresets, dialog.SelectedCategories);
        Assert.Contains("今のものに足し、同じ名前は上書きします", dialog.Items[1].Description);
        Assert.DoesNotContain("削除", dialog.Items[1].Description);
    }

    [Fact]
    public void Transferable_ExcludesWindow()
    {
        Assert.Equal(new[] { SettingsCategory.Folders, SettingsCategory.Export, SettingsCategory.SelectionAspect, SettingsCategory.ExportPresets, SettingsCategory.FilterPresets },
            SettingsCategories.Split(SettingsCategories.Transferable));
        Assert.All(SettingsCategories.Split(SettingsCategories.Transferable),
            c => Assert.False(string.IsNullOrWhiteSpace(SettingsCategories.ImportDescription(c))));
        Assert.Throws<ArgumentOutOfRangeException>(() => SettingsCategories.ImportDescription(SettingsCategory.Window));
    }

    [Fact]
    public void M38_ListsImportedCategories_AndSkippedPresets()
    {
        Assert.Equal("設定を読み込みました: 保存の設定、フィルターのプリセット",
            Messages.M38_SettingsImported(SettingsCategory.FilterPresets | SettingsCategory.Export));
        Assert.Equal("設定を読み込みました: 保存のプリセット ／ プリセットは 100 件までのため、3 件は読み込みませんでした",
            Messages.M38_SettingsImported(SettingsCategory.ExportPresets, 3));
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
