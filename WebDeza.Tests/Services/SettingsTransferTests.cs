using System.IO;
using System.Text.Json.Nodes;
using WebDeza.Composition;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Parameters;
using WebDeza.Models;
using WebDeza.Services;

namespace WebDeza.Tests.Services;

/// <summary>
/// 設定の書き出しと読み込み（設計書 F-17。V55。実装計画書 22-5）。
/// 書き出すのは、出力先と「開く」のフォルダ・保存の設定・比率・2 つのプリセット（ウィンドウと言語は書かない）。
/// 読み込みは、選んだまとまりだけを置き換え、プリセットは足して同じ名前は上書きする
/// </summary>
public sealed class SettingsTransferTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FormatRegistry _formats = new();
    private readonly FilterRegistry _filters = new();

    public SettingsTransferTests()
    {
        AppModules.Register(_formats, _filters, new WebDeza.Views.Canvas.ToolRegistry());
        _filters.Register(new FakeFilter("fake")); // 「量」0〜255、既定 0
    }

    public void Dispose() => _temp.Dispose();

    private string ExportPath => _temp.Combine("webDeza-settings_20261205.json");

    private SettingsService Service() => new(_formats, _temp.Combine("settings.json"), _filters);

    private static ParameterValues Quality(int quality) => ParameterValues.Empty.With("quality", quality);

    private static ParameterValues Amount(int amount) => ParameterValues.Empty.With(FakeFilter.AmountKey, amount);

    private static ExportPresetData Export(string name, int quality = 70) => new() { Name = name, FormatId = "jpeg", Options = Quality(quality) };

    private static FilterPresetData Filter(string name, int amount = 10, string filterId = "fake")
        => new() { Name = name, FilterId = filterId, Values = Amount(amount) };

    /// <summary>どの項目も既定値と違う設定（検証済みの形にしておく）</summary>
    private AppSettings Changed()
    {
        var settings = new AppSettings
        {
            OutputFolder = @"D:\web\out",
            LastOpenFolder = @"D:\photos",
            Export = new ExportSettingsData { FormatId = "png", UseSizeLimit = true, SizeLimitKB = 200, Background = "#336699" },
            SelectionAspect = SelectionAspectData.Fixed(16, 9),
            WindowLeft = 10, WindowTop = 20, WindowWidth = 1500, WindowHeight = 950, WindowMaximized = true,
            ExportDialogWidth = 1200, ExportDialogHeight = 800, ExportPreviewSideBySide = false,
            Language = "en",
            Theme = "light",
            ExportPresets = [Export("Web"), Export("高画質", 95)],
            FilterPresets = [Filter("弱め"), Filter("強め", 200)],
        };
        Service().Validate(settings, new List<string>());
        return settings;
    }

    private static object Part(AppSettings s, SettingsCategory category) => category switch
    {
        SettingsCategory.Folders => (s.OutputFolder, s.LastOpenFolder),
        SettingsCategory.Export => (s.Export.ToExportSettings(), s.Export.UseSizeLimit, s.Export.SizeLimitKB),
        SettingsCategory.SelectionAspect => (s.SelectionAspect.Kind, s.SelectionAspect.Width, s.SelectionAspect.Height),
        SettingsCategory.ExportPresets => string.Join("|", s.ExportPresets.Select(p => $"{p.Name}:{p.FormatId}:{p.Options}")),
        SettingsCategory.FilterPresets => string.Join("|", s.FilterPresets.Select(p => $"{p.Name}:{p.FilterId}:{p.Values}")),
        _ => throw new ArgumentOutOfRangeException(nameof(category)),
    };

    private SettingsImportException ImportFails(string json)
    {
        File.WriteAllText(ExportPath, json);
        return Assert.Throws<SettingsImportException>(() => Service().ImportFrom(ExportPath));
    }

    // ---------------------------------------------------------------- 書き出し

    [Fact]
    public void ExportTo_WritesHeaderFirst_AndOnlyTransferableItems()
    {
        Service().ExportTo(Changed(), ExportPath);

        var json = JsonNode.Parse(File.ReadAllText(ExportPath))!.AsObject();
        Assert.Equal(new[] { "Format", "Version", "OutputFolder", "LastOpenFolder", "Export", "SelectionAspect", "ExportPresets", "FilterPresets" },
            json.Select(p => p.Key)); // 先頭に、webDeza の設定であることと形の版。ウィンドウ・ダイアログの大きさ・言語・テーマは書かない
        Assert.Equal("webDeza-settings", json["Format"]!.GetValue<string>());
        Assert.Equal(1, json["Version"]!.GetValue<int>());
        Assert.Equal(70, json["ExportPresets"]![0]!["Options"]!["quality"]!.GetValue<long>());
        Assert.Contains("\"高画質\"", File.ReadAllText(ExportPath)); // 日本語はエスケープせずに書く（人が開いて読めるように）
        Assert.False(File.Exists(ExportPath + ".tmp")); // 一時ファイルは残さない
    }

    [Fact]
    public void ExportTo_OverwritesExistingFile()
    {
        File.WriteAllText(ExportPath, "古いファイル");

        Service().ExportTo(Changed(), ExportPath);

        Assert.StartsWith("{", File.ReadAllText(ExportPath));
    }

    [Fact]
    public void ExportTo_CannotWrite_Throws_AndLeavesNoTempFile()
    {
        var path = _temp.Combine("無いフォルダ", "settings.json");

        Assert.ThrowsAny<IOException>(() => Service().ExportTo(Changed(), path));

        File.WriteAllText(ExportPath, "読み取り専用");
        File.SetAttributes(ExportPath, FileAttributes.ReadOnly);
        try
        {
            Assert.ThrowsAny<Exception>(() => Service().ExportTo(Changed(), ExportPath));
            Assert.Equal("読み取り専用", File.ReadAllText(ExportPath));
            Assert.False(File.Exists(ExportPath + ".tmp"));
        }
        finally
        {
            File.SetAttributes(ExportPath, FileAttributes.Normal);
        }
    }

    // ---------------------------------------------------------------- 読み込み（ファイル）

    [Fact]
    public void ExportThenImport_AllCategories_IsSame_ExceptWindowLanguageAndTheme()
    {
        var source = Changed();
        Service().ExportTo(source, ExportPath);

        var result = Service().ImportFrom(ExportPath);
        var target = new AppSettings { Language = "ja", Theme = "system", WindowWidth = 800 };
        int skipped = Service().Import(target, result.Settings, result.Categories);

        Assert.Equal(SettingsCategories.Transferable, result.Categories);
        Assert.Empty(result.Messages);
        Assert.Equal(0, skipped);
        foreach (var category in SettingsCategories.Split(SettingsCategories.Transferable))
            Assert.Equal(Part(source, category), Part(target, category));
        Assert.Equal(("ja", 800.0, false, true), (target.Language, target.WindowWidth, target.WindowMaximized, target.ExportPreviewSideBySide));
        Assert.Equal("system", target.Theme); // テーマは読み込まない（実装計画書 Q26 ④）
    }

    [Fact]
    public void ImportFrom_CategoriesAreOnlyItemsInFile()
    {
        File.WriteAllText(ExportPath, """
            { "Format": "webDeza-settings", "Version": 1, "LastOpenFolder": "D:\\photos", "FilterPresets": [], "Export": null,
              "WindowWidth": 2000, "Language": "en" }
            """);

        var result = Service().ImportFrom(ExportPath);

        Assert.Equal(SettingsCategory.Folders | SettingsCategory.FilterPresets, result.Categories); // null の項目は無いものとする
    }

    [Fact]
    public void ImportFrom_ValidatesValues_LikeSettingsFile()
    {
        File.WriteAllText(ExportPath, """
            { "Format": "webDeza-settings", "Version": 1,
              "Export": { "FormatId": "avif-plugin", "SizeLimitKB": 0, "Background": "red" },
              "SelectionAspect": { "Kind": "fixed", "Width": 0, "Height": 9 },
              "ExportPresets": [ { "Name": " ", "FormatId": "jpeg" }, { "Name": "a", "FormatId": "jpeg", "Options": { "quality": 500 } } ],
              "FilterPresets": [ { "Name": "b", "FilterId": "fake", "Values": { "amount": 999 } }, { "Name": "c", "FilterId": "plugin-filter" } ] }
            """);

        var result = Service().ImportFrom(ExportPath);
        var s = result.Settings;

        Assert.Equal(("jpeg", 300L, "#FFFFFF"), (s.Export.FormatId, s.Export.SizeLimitKB, s.Export.Background));
        Assert.Equal(new[] { "形式「avif-plugin」が見つからないため、JPEG にしました。" }, result.Messages); // M25
        Assert.Equal(SelectionAspectData.FreeKind, s.SelectionAspect.Kind);
        var preset = Assert.Single(s.ExportPresets);
        Assert.Equal(Quality(85), preset.Options);
        Assert.Equal(new[] { Amount(0), null }, s.FilterPresets.Select(p => p.Values)); // 登録されていないフィルターのものは残す
    }

    [Fact]
    public void ImportFrom_M25_OnlyWhenFileHasExport()
    {
        File.WriteAllText(ExportPath, """{ "Format": "webDeza-settings", "Version": 1, "OutputFolder": "D:\\out" }""");

        Assert.Empty(Service().ImportFrom(ExportPath).Messages);
    }

    [Theory]
    [InlineData("{ broken", "ファイルが壊れています")]
    [InlineData("""{ "Format": "webDeza-settings", "Version": 1, "Export": [1, 2] }""", "ファイルが壊れています")]
    [InlineData("""{ "OutputFolder": "D:\\out" }""", "webDeza の設定ファイルではありません")]            // webDeza の設定ファイル（settings.json）そのもの
    [InlineData("""{ "Format": "other-app", "Version": 1 }""", "webDeza の設定ファイルではありません")]
    [InlineData("""[1, 2, 3]""", "webDeza の設定ファイルではありません")]
    [InlineData("""{ "Format": "webDeza-settings" }""", "webDeza の設定ファイルではありません")]
    [InlineData("""{ "Format": "webDeza-settings", "Version": "1" }""", "webDeza の設定ファイルではありません")]
    [InlineData("""{ "Format": "webDeza-settings", "Version": 0 }""", "webDeza の設定ファイルではありません")]
    [InlineData("""{ "Format": "webDeza-settings", "Version": 2, "OutputFolder": "D:\\out" }""", "新しい版の webDeza で書き出したファイルです（版 2）")]
    [InlineData("""{ "Format": "webDeza-settings", "Version": 1, "WindowWidth": 800, "Language": "en" }""", "読み込める項目がありません")]
    [InlineData("", "ファイルが壊れています")]
    public void ImportFrom_BadFile_ThrowsWithReason(string json, string reason)
    {
        Assert.Equal(reason, ImportFails(json).Message);
    }

    [Fact]
    public void ImportFrom_MissingFile_ThrowsWithReason()
    {
        var ex = Assert.Throws<SettingsImportException>(() => Service().ImportFrom(_temp.Combine("無い.json")));

        Assert.IsAssignableFrom<IOException>(ex.InnerException);
    }

    // ---------------------------------------------------------------- 読み込み（入れ方）

    [Theory]
    [InlineData(SettingsCategory.Folders)]
    [InlineData(SettingsCategory.Export)]
    [InlineData(SettingsCategory.SelectionAspect)]
    [InlineData(SettingsCategory.Folders | SettingsCategory.SelectionAspect)]
    public void Import_OnlySelectedCategoriesChange(SettingsCategory categories)
    {
        Service().ExportTo(Changed(), ExportPath);
        var result = Service().ImportFrom(ExportPath);
        var target = new AppSettings();
        Service().Validate(target, new List<string>());

        Service().Import(target, result.Settings, categories);

        var untouched = new AppSettings();
        Service().Validate(untouched, new List<string>());
        foreach (var category in SettingsCategories.Split(SettingsCategories.Transferable))
            Assert.Equal(Part(categories.HasFlag(category) ? Changed() : untouched, category), Part(target, category));
    }

    [Fact]
    public void Import_IgnoresWindowCategory()
    {
        var target = new AppSettings { WindowWidth = 800 };

        Service().Import(target, Changed(), SettingsCategory.Window | SettingsCategory.Folders);

        Assert.Equal(800, target.WindowWidth);
        Assert.Equal(@"D:\web\out", target.OutputFolder);
    }

    [Fact]
    public void Import_FolderThatDoesNotExist_IsImportedAsIs()
    {
        var target = new AppSettings { OutputFolder = _temp.Path };

        Service().Import(target, new AppSettings { OutputFolder = @"Z:\無いフォルダ", LastOpenFolder = null }, SettingsCategory.Folders);

        Assert.Equal((@"Z:\無いフォルダ", (string?)null), (target.OutputFolder, target.LastOpenFolder));
    }

    [Fact]
    public void Import_ExportPresets_AddsAndOverwritesSameNameInPlace()
    {
        var target = new AppSettings { ExportPresets = [Export("a", 10), Export("Web", 20), Export("b", 30)] };
        var old = target.ExportPresets;
        var imported = new AppSettings { ExportPresets = [Export("新しい", 40), Export("WEB", 50)] };

        int skipped = Service().Import(target, imported, SettingsCategory.ExportPresets);

        Assert.Equal(0, skipped);
        Assert.Equal(new[] { "a:10", "WEB:50", "b:30", "新しい:40" },
            target.ExportPresets.Select(p => $"{p.Name}:{p.Options!.Get<int>("quality")}")); // 同じ名前は位置を変えずに上書き、ほかは後ろに足す
        Assert.Equal(3, old.Count); // 新しいリストにする
    }

    [Fact]
    public void Import_FilterPresets_SameNameInOtherFilterIsAdded()
    {
        var target = new AppSettings { FilterPresets = [Filter("弱め", 10), Filter("弱め", 5, "other")] };
        var imported = new AppSettings { FilterPresets = [Filter("弱め", 99), Filter("強め", 200, "other")] };

        Service().Import(target, imported, SettingsCategory.FilterPresets);

        Assert.Equal(new[] { "弱め:fake:99", "弱め:other:5", "強め:other:200" },
            target.FilterPresets.Select(p => $"{p.Name}:{p.FilterId}:{p.Values!.Get<int>(FakeFilter.AmountKey)}"));
    }

    [Fact]
    public void Import_Presets_OverLimitAreSkipped_ButOverwriteWorks()
    {
        var target = new AppSettings { ExportPresets = Enumerable.Range(1, PresetName.MaxCount - 1).Select(i => Export($"p{i}")).ToList() };
        var imported = new AppSettings { ExportPresets = [Export("p1", 99), Export("x"), Export("y"), Export("z")] };

        int skipped = Service().Import(target, imported, SettingsCategory.ExportPresets);

        Assert.Equal(2, skipped); // 99 件 + x で 100 件。y と z は足さない
        Assert.Equal(PresetName.MaxCount, target.ExportPresets.Count);
        Assert.Equal(99, target.ExportPresets[0].Options!.Get<int>("quality"));
        Assert.Equal("x", target.ExportPresets[^1].Name);
    }

    [Fact]
    public void Import_ExportAndPresetsTogether_CountsSkippedFromBoth()
    {
        var target = new AppSettings
        {
            ExportPresets = Enumerable.Range(1, PresetName.MaxCount).Select(i => Export($"p{i}")).ToList(),
            FilterPresets = Enumerable.Range(1, PresetName.MaxCount).Select(i => Filter($"f{i}")).ToList(),
        };
        var imported = new AppSettings { ExportPresets = [Export("x")], FilterPresets = [Filter("y"), Filter("f1", 1)] };

        int skipped = Service().Import(target, imported, SettingsCategory.ExportPresets | SettingsCategory.FilterPresets);

        Assert.Equal(2, skipped);
        Assert.Equal(1, target.FilterPresets[0].Values!.Get<int>(FakeFilter.AmountKey));
    }
}
