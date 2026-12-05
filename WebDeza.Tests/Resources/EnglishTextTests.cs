using System.Globalization;
using WebDeza.ViewModels;

namespace WebDeza.Tests.Resources;

/// <summary>
/// 英語の画面の文（設計書 F-16。実装計画書 21-2・21-3）。値を入れる文が、英語の語順で組み立てられることを確かめる。
/// 表示言語は、このスレッドだけを英語にする（ほかのテストは日本語のまま）
/// </summary>
public class EnglishTextTests
{
    private static T InEnglish<T>(Func<T> func)
    {
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            return func();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void Messages_AreEnglish()
    {
        Assert.Equal("Opened 3 file(s). Skipped 1 unsupported file(s).", InEnglish(() => Messages.M09_Opened(3, 1)));
        Assert.Equal("Exported: a.jpg (182.4 KB)", InEnglish(() => Messages.M04_Exported("a.jpg", "182.4 KB")));
        Assert.Equal("Could not open the user guide.\n\nURL: u\nDetails: d", InEnglish(() => Messages.M31_UserGuideOpenFailed("u", "d")));
        Assert.Equal("Could not open 1 file(s).\nb.png: x", InEnglish(() => Messages.M29_OpenFailed([("b.png", "x")])));
        Assert.Equal("Settings were reset to their defaults: Window position and size, Export settings",
            InEnglish(() => Messages.M33_SettingsReset(Models.SettingsCategory.Export | Models.SettingsCategory.Window)));
    }

    [Fact]
    public void SettingsResetDialog_IsEnglish()
    {
        var dialog = InEnglish(SettingsCategoryDialogViewModel.ForReset);

        Assert.Equal(("Reset to Defaults", "Reset"), (dialog.Title, dialog.AcceptText));
        Assert.Equal(new[] { "Window position and size", "Output folder and Open folder", "Export settings", "Selection aspect ratio", "Export presets", "Filter presets" },
            dialog.Items.Select(i => i.Name));
    }

    [Fact]
    public void SettingsTransferTexts_AreEnglish()
    {
        var dialog = InEnglish(() => SettingsCategoryDialogViewModel.ForImport(Models.SettingsCategories.Transferable));

        Assert.Equal(("Import Settings", "Import"), (dialog.Title, dialog.AcceptText));
        Assert.Equal("Settings were imported: Export settings, Filter presets",
            InEnglish(() => Messages.M38_SettingsImported(Models.SettingsCategory.Export | Models.SettingsCategory.FilterPresets)));
        Assert.Equal("Settings were imported: Export presets / 2 preset(s) were not imported because up to 100 presets can be saved",
            InEnglish(() => Messages.M38_SettingsImported(Models.SettingsCategory.ExportPresets, 2)));
        Assert.Equal("Could not import the settings. (x)", InEnglish(() => Messages.M37_SettingsImportFailed("x")));
        Assert.Equal("Settings were exported: a.json", InEnglish(() => Messages.M40_SettingsExported("a.json")));
    }

    [Fact]
    public void NameInputReason_IsEnglish()
    {
        Assert.Equal("Enter a name of 1 to 50 characters without line breaks or tabs.",
            InEnglish(() => new NameInputDialogViewModel("t", "l") { Name = " " }.ErrorText));
    }

    [Fact]
    public void HistoryHeader_IsEnglish()
    {
        var header = InEnglish(() => MainViewModel.HistoryHeader(
            MainViewModel.CropEditName, WebDeza.Resources.Strings.Menu_Edit_Undo, WebDeza.Resources.Strings.Menu_Edit_UndoNamed));

        Assert.Equal("_Undo: Crop", header);
    }

    [Fact]
    public void ExportDialogTexts_AreEnglish()
    {
        Assert.Equal("JPEG Quality 72 / 198.6 KB", InEnglish(() => ExportDialogViewModel.FormatPreviewHeadline("JPEG", 72, 203_366)));
        Assert.Equal("PNG / 1.46 MB", InEnglish(() => ExportDialogViewModel.FormatPreviewHeadline("PNG", null, 1_536_000)));
        Assert.Equal("182.4 KB (6% of the original file)", InEnglish(() => ExportDialogViewModel.FormatFileSize(186_778, 3_000_000)));
        Assert.Equal("Calculating…", InEnglish(() => ExportDialogViewModel.CalculatingText));
    }

    [Fact]
    public void ImageSizeTexts_AreEnglish()
    {
        Assert.Equal("Enter whole numbers from 1 to 30000 px for the width and height.", InEnglish(() => ImageSizeDialogViewModel.OutOfRangeText));
        Assert.Equal("Too large (width × height exceeds the limit).", InEnglish(() => ImageSizeDialogViewModel.TooLargeText));
    }

    [Fact]
    public void StatusBarZoomTexts_AreEnglish()
    {
        // 実装計画書 23-2: ステータスバーの倍率の操作（ボタンはツールバーにあったときの文字のまま）
        Assert.Equal(("Zoom", "Zoom", "Zoom (type a value and press Enter)"),
            InEnglish(() => (WebDeza.Resources.Strings.Status_Zoom_Name, WebDeza.Resources.Strings.Status_ZoomSlider_ToolTip,
                WebDeza.Resources.Strings.Status_ZoomInput_ToolTip)));
        Assert.Equal("Fit to Window (Ctrl+0)", InEnglish(() => WebDeza.Resources.Strings.Toolbar_Fit_ToolTip));
        Assert.Equal("_Zoom Level…", InEnglish(() => WebDeza.Resources.Strings.Menu_View_ZoomLevel));
    }

    [Fact]
    public void JapaneseIsUnchanged_InOtherTests()
    {
        // このクラスの外（ほかのテスト）は日本語のまま（TestCulture）
        Assert.Equal("JPEG 品質 72 ／ 198.6 KB", ExportDialogViewModel.FormatPreviewHeadline("JPEG", 72, 203_366));
        Assert.Equal("182.4 KB（元ファイルの 6%）", ExportDialogViewModel.FormatFileSize(186_778, 3_000_000));
    }
}
