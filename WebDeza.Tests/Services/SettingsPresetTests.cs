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
/// プリセットの持ち方と検証（設計書 F-17。V52。実装計画書 22-2）。
/// 名前は前後の空白を除いて 1〜50 文字、同じ種類で同じ名前は先のものだけ、数はそれぞれ 100 まで。
/// 値は記述に合わせ、登録されていない形式とフィルターのものはそのまま残す
/// </summary>
public sealed class SettingsPresetTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FormatRegistry _formats = new();
    private readonly FilterRegistry _filters = new();

    public SettingsPresetTests()
    {
        AppModules.Register(_formats, _filters, new WebDeza.Views.Canvas.ToolRegistry());
        _filters.Register(new FakeFilter("fake")); // 「量」0〜255、既定 0
    }

    public void Dispose() => _temp.Dispose();

    private string SettingsPath => _temp.Combine("settings.json");

    private SettingsService Service() => new(_formats, SettingsPath, _filters);

    private SettingsLoadResult LoadJson(string json)
    {
        File.WriteAllText(SettingsPath, json);
        return Service().Load();
    }

    private static ParameterValues Quality(int quality) => ParameterValues.Empty.With("quality", quality);

    private static ParameterValues Amount(int amount) => ParameterValues.Empty.With(FakeFilter.AmountKey, amount);

    private static ExportPresetData Export(string name, string formatId = "jpeg") => new() { Name = name, FormatId = formatId, Options = Quality(70) };

    private static FilterPresetData Filter(string name, string filterId = "fake") => new() { Name = name, FilterId = filterId, Values = Amount(10) };

    // ---------------------------------------------------------------- 保存して読み直す

    [Fact]
    public void SaveThenLoad_Presets_RoundTrip()
    {
        Service().Save(new AppSettings
        {
            ExportPresets =
            [
                new() { Name = "Web 用", FormatId = "jpeg", Options = Quality(72), UseSizeLimit = true, SizeLimitKB = 200, Background = "#336699" },
                new() { Name = "透過 PNG", FormatId = "png", Options = ParameterValues.Empty.With("interlace", true) },
            ],
            FilterPresets =
            [
                new() { Name = "弱め", FilterId = "fake", Values = Amount(10) },
                new() { Name = "強め", FilterId = "fake", Values = Amount(200) },
            ],
        });

        var result = Service().Load();

        Assert.Empty(result.Messages);
        var e = result.Settings.ExportPresets;
        Assert.Equal(new[] { "Web 用", "透過 PNG" }, e.Select(p => p.Name));
        Assert.Equal(("jpeg", Quality(72), true, 200L, "#336699"), (e[0].FormatId, e[0].Options, e[0].UseSizeLimit, e[0].SizeLimitKB, e[0].Background));
        Assert.Equal(("png", ParameterValues.Empty.With("interlace", true), false), (e[1].FormatId, e[1].Options, e[1].UseSizeLimit));
        var f = result.Settings.FilterPresets;
        Assert.Equal(new[] { ("弱め", "fake", Amount(10)), ("強め", "fake", Amount(200)) }, f.Select(p => (p.Name, p.FilterId, p.Values!)));
    }

    [Fact]
    public void Save_WritesPresetsAsJsonArrays()
    {
        Service().Save(new AppSettings { ExportPresets = [Export("a")], FilterPresets = [Filter("b")] });

        var json = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal("a", json["ExportPresets"]![0]!["Name"]!.GetValue<string>());
        Assert.Equal(70, json["ExportPresets"]![0]!["Options"]!["quality"]!.GetValue<long>());
        Assert.Null(json["ExportPresets"]![0]!["OutputFolder"]); // 出力先は入れない（Q23 ②）
        Assert.Equal(10, json["FilterPresets"]![0]!["Values"]!["amount"]!.GetValue<long>());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "ExportPresets": null, "FilterPresets": null }""")]
    [InlineData("""{ "ExportPresets": [null], "FilterPresets": [null] }""")]
    public void Load_MissingOrNullPresets_AreEmpty(string json)
    {
        var result = LoadJson(json);

        Assert.Empty(result.Settings.ExportPresets);
        Assert.Empty(result.Settings.FilterPresets);
        Assert.Empty(result.Messages);
    }

    // ---------------------------------------------------------------- 名前の規則

    [Theory]
    [InlineData("Web", "Web")]
    [InlineData("  Web 用  ", "Web 用")]   // 前後の空白は除く
    [InlineData("　全角の空白　", "全角の空白")]
    [InlineData("", null)]
    [InlineData("   ", null)]              // 空白だけ
    [InlineData("a\nb", null)]             // 改行
    [InlineData("a\tb", null)]             // タブ
    public void PresetName_Normalize(string name, string? expected)
    {
        Assert.Equal(expected, PresetName.Normalize(name));
    }

    [Fact]
    public void PresetName_Length_UpTo50TextElements()
    {
        Assert.Equal(new string('あ', 50), PresetName.Normalize(new string('あ', 50)));
        Assert.Null(PresetName.Normalize(new string('あ', 51)));
        // 組み合わせた文字（絵文字・結合文字）も 1 文字と数える
        var emoji = string.Concat(Enumerable.Repeat("👍", 50));
        Assert.Equal(emoji, PresetName.Normalize(emoji));
        Assert.Null(PresetName.Normalize(emoji + "👍"));
        Assert.Null(PresetName.Normalize(null));
    }

    [Fact]
    public void Validate_InvalidNames_AreDropped_AndNamesAreTrimmed()
    {
        var service = Service();

        var export = service.ValidateExportPresets([Export(""), Export("  "), Export(new string('x', 51)), Export(" 残す "), Export("a\r\nb")]);
        var filter = service.ValidateFilterPresets([Filter(""), Filter(new string('x', 51)), Filter(" 残す ")]);

        Assert.Equal(new[] { "残す" }, export.Select(p => p.Name));
        Assert.Equal(new[] { "残す" }, filter.Select(p => p.Name));
    }

    [Fact]
    public void Validate_SameName_KeepsFirst_IgnoringCase()
    {
        var service = Service();

        var export = service.ValidateExportPresets([Export("Web", "jpeg"), Export("web ", "png"), Export("WEB", "bmp"), Export("Print")]);

        Assert.Equal(new[] { ("Web", "jpeg"), ("Print", "jpeg") }, export.Select(p => (p.Name, p.FormatId)));
    }

    [Fact]
    public void Validate_FilterPresets_SameNameIsAllowedForOtherFilters()
    {
        // フィルターのプリセットの名前は、同じフィルターの中で重ならなければよい
        var service = Service();

        var filter = service.ValidateFilterPresets([Filter("弱め", "fake"), Filter("弱め", "mosaic"), Filter("弱め", "fake"), Filter("弱め", "FAKE")]);

        // フィルターの Id は大文字小文字を区別する（FilterRegistry と同じ）ので、"FAKE" は別のフィルター（登録されていない）
        Assert.Equal(new[] { "fake", "mosaic", "FAKE" }, filter.Select(p => p.FilterId));
    }

    [Fact]
    public void Validate_MoreThan100_DropsFrom101st()
    {
        var service = Service();
        var names = Enumerable.Range(1, 101).Select(i => $"p{i}").ToList();

        var export = service.ValidateExportPresets(names.Select(n => Export(n)));
        var filter = service.ValidateFilterPresets(names.Select(n => Filter(n)));

        Assert.Equal(100, export.Count);
        Assert.Equal("p100", export[^1].Name);
        Assert.Equal(100, filter.Count);
        Assert.Equal("p100", filter[^1].Name);
    }

    [Fact]
    public void Validate_DroppedPresets_DoNotCountTowardLimit()
    {
        // 捨てたもの（名前が規則に合わない・重なる）は 100 件に数えない
        var service = Service();
        var presets = new[] { Export(""), Export("p1"), Export("P1") }.Concat(Enumerable.Range(2, 99).Select(i => Export($"p{i}")));

        Assert.Equal(100, service.ValidateExportPresets(presets).Count);
    }

    // ---------------------------------------------------------------- 値の検証

    [Fact]
    public void Validate_ExportPreset_OutOfRangeValuesBecomeDefault()
    {
        var result = LoadJson("""
            { "ExportPresets": [
                { "Name": "a", "FormatId": "jpeg", "Options": { "quality": 500, "unknown": 1 }, "SizeLimitKB": 0, "Background": "red" },
                { "Name": "b", "FormatId": "jpeg", "Options": null, "SizeLimitKB": 2000000, "Background": "#abcdef" },
                { "Name": "c", "FormatId": "jpeg", "Options": { "quality": 40 }, "UseSizeLimit": true, "SizeLimitKB": 150 } ] }
            """);

        var p = result.Settings.ExportPresets;
        Assert.Equal((Quality(85), 300L, "#FFFFFF"), (p[0].Options, p[0].SizeLimitKB, p[0].Background));   // 知らないキーも捨てる
        Assert.Equal((Quality(85), 300L, "#ABCDEF"), (p[1].Options, p[1].SizeLimitKB, p[1].Background));   // 色は大文字にそろえる
        Assert.Equal((Quality(40), true, 150L), (p[2].Options, p[2].UseSizeLimit, p[2].SizeLimitKB));
        Assert.Empty(result.Messages); // プリセットでは M25 などを出さない
    }

    [Theory]
    [InlineData("avif-plugin")] // 登録されていない形式（プラグインを外した場合など）
    [InlineData("webp")]        // 登録はあるが書き出せない形式
    public void Validate_ExportPreset_UnregisteredFormat_IsKeptAsIs(string formatId)
    {
        var result = LoadJson($$"""
            { "ExportPresets": [ { "Name": "a", "FormatId": "{{formatId}}", "Options": { "speed": 6, "quality": 500 }, "SizeLimitKB": 0 } ] }
            """);

        var p = Assert.Single(result.Settings.ExportPresets);
        Assert.Equal(formatId, p.FormatId);
        Assert.Equal(ParameterValues.Empty.With("speed", 6L).With("quality", 500L), p.Options); // オプションはそのまま
        Assert.Equal(300, p.SizeLimitKB);                                                        // 上限は形式によらず確かめる
        Assert.Equal("jpeg", result.Settings.Export.FormatId);                                   // 今の保存の設定は変わらない
        Assert.Empty(result.Messages);
    }

    [Fact]
    public void Validate_ExportPreset_EmptyFormatId_IsDropped()
    {
        Assert.Empty(LoadJson("""{ "ExportPresets": [ { "Name": "a", "FormatId": "" }, { "Name": "b", "FormatId": null } ] }""")
            .Settings.ExportPresets);
    }

    [Fact]
    public void Validate_FilterPreset_OutOfRangeValuesBecomeDefault()
    {
        var result = LoadJson("""
            { "FilterPresets": [
                { "Name": "a", "FilterId": "fake", "Values": { "amount": 300 } },
                { "Name": "b", "FilterId": "fake", "Values": { "amount": "many", "unknown": 1 } },
                { "Name": "c", "FilterId": "fake", "Values": null },
                { "Name": "d", "FilterId": "fake", "Values": { "amount": 128 } } ] }
            """);

        Assert.Equal(new[] { Amount(0), Amount(0), Amount(0), Amount(128) }, result.Settings.FilterPresets.Select(p => p.Values));
    }

    [Fact]
    public void Validate_FilterPreset_UnregisteredFilter_IsKeptAsIs()
    {
        var result = LoadJson("""
            { "FilterPresets": [ { "Name": "a", "FilterId": "plugin-filter", "Values": { "power": 999 } }, { "Name": "b", "FilterId": "" } ] }
            """);

        var p = Assert.Single(result.Settings.FilterPresets);
        Assert.Equal(("plugin-filter", ParameterValues.Empty.With("power", 999L)), (p.FilterId, p.Values));
    }

    [Fact]
    public void Validate_WithoutFilterRegistry_KeepsAllFilterPresetsAsIs()
    {
        // フィルターレジストリを渡さないときは、どのフィルターも登録されていないものとして扱う
        File.WriteAllText(SettingsPath, """{ "FilterPresets": [ { "Name": "a", "FilterId": "fake", "Values": { "amount": 300 } } ] }""");

        var p = Assert.Single(new SettingsService(_formats, SettingsPath).Load().Settings.FilterPresets);

        Assert.Equal(ParameterValues.Empty.With(FakeFilter.AmountKey, 300L), p.Values);
    }

    [Fact]
    public void Reset_ExportPresets_DeletesAllIncludingUnregisteredFormats()
    {
        // 「保存のプリセット」を戻すと、画面に出ない（登録されていない形式の）ものも含めて、すべて消える（22-3）
        var service = Service();
        var settings = new AppSettings { ExportPresets = [Export("a"), Export("b", "avif-plugin")], FilterPresets = [Filter("c")] };

        service.Reset(settings, SettingsCategory.Window);
        Assert.Equal(2, settings.ExportPresets.Count); // 選ばなければ消えない

        service.Reset(settings, SettingsCategory.ExportPresets);
        Assert.Empty(settings.ExportPresets);
        Assert.Single(settings.FilterPresets);         // フィルターのプリセットは、別のまとまり
    }

    [Fact]
    public void Reset_FilterPresets_DeletesAllIncludingUnregisteredFilters()
    {
        // 「フィルターのプリセット」を戻すと、画面に出ない（登録されていないフィルターの）ものも含めて、すべて消える（22-4）
        var service = Service();
        var settings = new AppSettings { ExportPresets = [Export("a")], FilterPresets = [Filter("b"), Filter("c", "plugin-filter")] };
        var old = settings.FilterPresets;

        service.Reset(settings, SettingsCategory.FilterPresets);

        Assert.Empty(settings.FilterPresets);
        Assert.Equal(2, old.Count);                    // 新しいリストにする（前のリストは変えない）
        Assert.Single(settings.ExportPresets);
    }
}
