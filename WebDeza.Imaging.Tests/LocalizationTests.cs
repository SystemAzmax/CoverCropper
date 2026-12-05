using System.Globalization;
using System.IO;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Parameters;
using WebDeza.Imaging.Wic;

namespace WebDeza.Imaging.Tests;

/// <summary>
/// エンジンと WIC プラグインの利用者に見える文字列（webDeza 設計書 F-16。実装計画書 21-4）。
/// フィルター・形式は、作ったときの表示言語で名前が決まるので、このスレッドだけ言語を変えて作る（ほかのテストは日本語のまま）
/// </summary>
public partial class LocalizationTests
{
    private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja-JP");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    public static TheoryData<string> ResourceFolders => new() { "WebDeza.Imaging", "WebDeza.Imaging.Wic" };

    [GeneratedRegex("[぀-ヿ一-鿿]")]
    private static partial Regex JapaneseChar();

    [GeneratedRegex(@"\{(\d+)(?:[,:][^}]*)?\}")]
    private static partial Regex Placeholder();

    private static T In<T>(CultureInfo culture, Func<T> func)
    {
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = culture;
        try
        {
            return func();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    /// <summary>エンジンのすべてのフィルター（引数の無いコンストラクターで作れる IImageFilter）を作る</summary>
    private static List<IImageFilter> CreateAllFilters() => typeof(IImageFilter).Assembly.GetTypes()
        .Where(t => typeof(IImageFilter).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false } && t.GetConstructor(Type.EmptyTypes) is not null)
        .OrderBy(t => t.Name, StringComparer.Ordinal)
        .Select(t => (IImageFilter)Activator.CreateInstance(t)!)
        .ToList();

    /// <summary>フィルターの表示名・パラメーターの名前・選択肢の文字</summary>
    private static IEnumerable<string> Texts(IImageFilter filter)
        => new[] { filter.DisplayName }.Concat(Texts(filter.Parameters));

    private static IEnumerable<string> Texts(IEnumerable<ParameterDescriptor> descriptors)
        => descriptors.SelectMany(d => new[] { d.DisplayName }.Concat(d.Choices?.Select(c => c.DisplayName) ?? []));

    [Fact]
    public void Filters_AreAllFound()
    {
        // 標準のフィルターは 16 種（設計書 F-06。ぼかしと、利用者が挙げた 15 種）
        Assert.Equal(16, CreateAllFilters().Count);
    }

    [Fact]
    public void Filters_InEnglish_HaveEnglishNames()
    {
        var filters = In(English, CreateAllFilters);

        Assert.All(filters, f => Assert.All(Texts(f), t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t), f.Id);
            Assert.False(JapaneseChar().IsMatch(t), $"{f.Id}: {t}");
        }));
        Assert.Equal("Blur", filters.Single(f => f.Id == BlurFilter.FilterId).DisplayName);
        Assert.Equal(new[] { "Fill with a color", "Wrap around" },
            filters.Single(f => f.Id == RasterFilter.FilterId).Parameters.Single(p => p.Kind == ParameterKind.Choice).Choices!.Select(c => c.DisplayName));
    }

    [Fact]
    public void Filters_InJapanese_HaveJapaneseNames()
    {
        // 日本語の名前は今までと同じ（日本語の画面と、日本語で判定するテストのため）
        var filters = In(Japanese, CreateAllFilters);

        Assert.All(filters, f => Assert.All(Texts(f), t => Assert.False(string.IsNullOrWhiteSpace(t), f.Id)));
        Assert.Equal("ぼかし", filters.Single(f => f.Id == BlurFilter.FilterId).DisplayName);
        Assert.Equal("CG原画調変換", filters.Single(f => f.Id == LineArtFilter.FilterId).DisplayName);
        Assert.All(filters, f => Assert.True(JapaneseChar().IsMatch(f.DisplayName), f.Id));
    }

    [Fact]
    public void Filters_SameParametersInBothLanguages_ExceptNames()
    {
        // 言語で変わるのは名前だけ（キー・種類・既定値・範囲・選択肢の値は同じ）
        var english = In(English, CreateAllFilters);
        var japanese = In(Japanese, CreateAllFilters);

        Assert.Equal(japanese.Select(f => f.Id), english.Select(f => f.Id));
        foreach (var (e, j) in english.Zip(japanese))
        {
            Assert.Equal(j.Parameters.Select(p => (p.Key, p.Kind, p.Default, p.Min, p.Max, p.Unit)),
                e.Parameters.Select(p => (p.Key, p.Kind, p.Default, p.Min, p.Max, p.Unit)));
            Assert.Equal(j.Parameters.Select(p => string.Join(",", p.Choices?.Select(c => c.Value) ?? [])),
                e.Parameters.Select(p => string.Join(",", p.Choices?.Select(c => c.Value) ?? [])));
        }
    }

    [Fact]
    public void WicFormats_InEnglish_HaveEnglishOptionsAndRequirements()
    {
        var registry = In(English, () =>
        {
            var formats = new FormatRegistry();
            formats.AddWicFormats();
            return formats;
        });

        var texts = registry.All.SelectMany(f => Texts(f.Encoder?.Options ?? []).Append(f.DisplayName).Concat(f.Requirement is { } r ? [r] : []));
        Assert.All(texts, t => Assert.False(JapaneseChar().IsMatch(t), t));
        Assert.Equal("Quality", registry.FindById(WicFormats.JpegId)!.Encoder!.Options.Single().DisplayName);
        Assert.Equal("\"WebP Image Extensions\" from the Microsoft Store", registry.FindById(WicFormats.WebpId)!.Requirement);
    }

    [Fact]
    public void WicFormats_InJapanese_AreUnchanged()
    {
        var registry = In(Japanese, () =>
        {
            var formats = new FormatRegistry();
            formats.AddWicFormats();
            return formats;
        });

        Assert.Equal("品質", registry.FindById(WicFormats.JpegId)!.Encoder!.Options.Single().DisplayName);
        Assert.Equal(new[] { "なし", "LZW", "ZIP" }, registry.FindById(WicFormats.TiffId)!.Encoder!.Options.Single().Choices!.Select(c => c.DisplayName));
        Assert.Equal("Microsoft Store の「WebP 画像拡張機能」", registry.FindById(WicFormats.WebpId)!.Requirement);
    }

    [Fact]
    public void UserVisibleExceptions_FollowUiCulture()
    {
        Assert.Equal("This file format is not supported.", In(English, () => UnsupportedImageFormatException.DefaultMessage));
        Assert.Equal("対応していないファイル形式です。", In(Japanese, () => UnsupportedImageFormatException.DefaultMessage));
        Assert.Equal("The image is too large (40000×30000).", In(English, () => new ImageTooLargeException(40000, 30000).Message));
        Assert.Equal("画像が大きすぎます（40000×30000）。", In(Japanese, () => new ImageTooLargeException(40000, 30000).Message));
    }

    [Theory]
    [MemberData(nameof(ResourceFolders))]
    public void Resources_EnglishAndJapaneseMatch(string project)
    {
        var english = LoadResx(project, "Strings.resx");
        var japanese = LoadResx(project, "Strings.ja.resx");

        Assert.Equal(english.Keys.Order(StringComparer.Ordinal), japanese.Keys.Order(StringComparer.Ordinal));
        Assert.All(english.Keys, key =>
        {
            Assert.False(string.IsNullOrWhiteSpace(english[key]), key);
            Assert.False(string.IsNullOrWhiteSpace(japanese[key]), key);
            Assert.Equal(Placeholders(english[key]), Placeholders(japanese[key]));
        });

        // ビルドした DLL（英語）とサテライト（ja）から、resx の値がそのまま出る
        var assembly = project == "WebDeza.Imaging" ? typeof(IImageFilter).Assembly : typeof(WicFormats).Assembly;
        var manager = new ResourceManager($"{project}.Resources.Strings", assembly);
        Assert.All(english, pair => Assert.Equal(pair.Value, manager.GetString(pair.Key, English)));
        Assert.All(japanese, pair => Assert.Equal(pair.Value, manager.GetString(pair.Key, Japanese)));
    }

    private static int[] Placeholders(string text)
        => Placeholder().Matches(text).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct().Order().ToArray();

    private static Dictionary<string, string> LoadResx(string project, string fileName)
        => XDocument.Load(FindRepoFile(project, "Resources", fileName)).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!, StringComparer.Ordinal);

    private static string FindRepoFile(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CoverCropper.slnx")))
                return Path.Combine([dir.FullName, .. parts]);
        }
        throw new InvalidOperationException("リポジトリのフォルダ（CoverCropper.slnx）が見つからない");
    }
}
