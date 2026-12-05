using System.IO;
using System.Text.Json;
using WebDeza.Core;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Parameters;
using WebDeza.Models;

namespace WebDeza.Services;

/// <summary>読み込んだ設定と、起動時にステータスバーに出すメッセージ（M20・M25）</summary>
/// <param name="Settings">検証済みの設定</param>
/// <param name="Messages">出すメッセージ（無ければ空）</param>
public sealed record SettingsLoadResult(AppSettings Settings, IReadOnlyList<string> Messages);

/// <summary>設定の書き出しのファイルを読んだ結果（設計書 F-17）</summary>
/// <param name="Settings">ファイルの値（検証済み。ファイルに無い項目は既定値）</param>
/// <param name="Categories">ファイルにあるまとまり（読み込むダイアログに並べるもの）</param>
/// <param name="Messages">保存の設定を読み込むときに出すメッセージ（登録されていない形式の M25。無ければ空）</param>
public sealed record SettingsImportResult(AppSettings Settings, SettingsCategory Categories, IReadOnlyList<string> Messages);

/// <summary>設定の書き出しのファイルを読めなかった（メッセージは M37 の詳細に入れる、利用者向けの理由）</summary>
public sealed class SettingsImportException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// 設定（%APPDATA%\webDeza\settings.json）の読み書きと、値の検証（設計書 F-12）。
/// </summary>
public sealed class SettingsService
{
    /// <summary>既定の形式（登録されていない形式のときに使う）</summary>
    public const string DefaultFormatId = "jpeg";

    /// <summary>背景色の既定値</summary>
    public const string DefaultBackground = "#FFFFFF";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new ParameterValuesJsonConverter() },
    };

    /// <summary>書き出しの書き方: 人が開いて読むこともあるので、日本語などはエスケープせずにそのまま書く（読むときは同じ）</summary>
    private static readonly JsonSerializerOptions ExportJsonOptions = new(JsonOptions)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly FormatRegistry _formats;
    private readonly FilterRegistry _filters;
    private readonly JsonSettingsService<AppSettings> _file;

    /// <param name="formats">形式レジストリ（形式の Id とオプションの検証に使う）</param>
    /// <param name="filters">フィルターレジストリ（フィルターのプリセットの検証に使う。null ならフィルターは登録されていないものとして扱う）</param>
    public SettingsService(FormatRegistry formats, FilterRegistry? filters = null)
        : this(formats, AppPaths.GetSettingsFile(AppInfo.ProductName), filters) { }

    /// <param name="formats">形式レジストリ（形式の Id とオプションの検証に使う）</param>
    /// <param name="path">設定ファイルのパス</param>
    /// <param name="filters">フィルターレジストリ（フィルターのプリセットの検証に使う。null ならフィルターは登録されていないものとして扱う）</param>
    public SettingsService(FormatRegistry formats, string path, FilterRegistry? filters = null)
    {
        ArgumentNullException.ThrowIfNull(formats);
        _formats = formats;
        _filters = filters ?? new FilterRegistry();
        _file = new JsonSettingsService<AppSettings>(path, JsonOptions);
    }

    /// <summary>設定ファイルのパス</summary>
    public string FilePath => _file.FilePath;

    /// <summary>
    /// 設定を読み、値を検証して返す。ファイルが無ければ既定値。
    /// 壊れているときは既定値にして M20、登録されていない形式は JPEG にして M25（例外は投げない）
    /// </summary>
    public SettingsLoadResult Load()
    {
        var messages = new List<string>();
        var settings = _file.Load();
        if (_file.LastLoadError is not null)
            messages.Add(WebDeza.Messages.M20_SettingsLoadFailed);

        Validate(settings, messages);
        return new SettingsLoadResult(settings, messages);
    }

    /// <summary>
    /// 設定の表示の言語（"ja"・"en"。選んでいない・知らない値・読めないときは null）だけを読む（設計書 F-16）。
    /// 起動の最初、形式とフィルターを登録する前に使う（形式のオプションやフィルターの名前は、登録のときの表示言語で作るため）。
    /// ほかの項目の検証はしない（形式の登録の後に <see cref="Load"/> で行う）
    /// </summary>
    public static string? LoadLanguage() => LoadLanguage(AppPaths.GetSettingsFile(AppInfo.ProductName));

    /// <inheritdoc cref="LoadLanguage()"/>
    /// <param name="path">設定ファイルのパス</param>
    public static string? LoadLanguage(string path)
        => DisplayLanguage.Normalize(new JsonSettingsService<AppSettings>(path, JsonOptions).Load().Language);

    /// <summary>設定を書く（一時ファイルに書いてから置き換える）</summary>
    public void Save(AppSettings settings) => _file.Save(settings);

    /// <summary>初回起動時の書き出しの設定（JPEG・品質 85・背景は白）</summary>
    public ExportSettingsData CreateDefaultExport()
    {
        var export = new ExportSettingsData();
        ValidateExport(export, new HashSet<string>(StringComparer.Ordinal), new List<string>());
        return export;
    }

    /// <summary>
    /// 選んだまとまりの項目だけを既定値にする（設計書 F-17。ファイルには書かない。書くのは呼ぶ側）。
    /// ほかのまとまりの項目と、表示の言語は変えない（Q22 ④）
    /// </summary>
    public void Reset(AppSettings settings, SettingsCategory categories)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var defaults = new AppSettings();

        if (categories.HasFlag(SettingsCategory.Window))
        {
            settings.WindowLeft = defaults.WindowLeft;
            settings.WindowTop = defaults.WindowTop;
            settings.WindowWidth = defaults.WindowWidth;
            settings.WindowHeight = defaults.WindowHeight;
            settings.WindowMaximized = defaults.WindowMaximized;
            settings.ExportDialogWidth = defaults.ExportDialogWidth;
            settings.ExportDialogHeight = defaults.ExportDialogHeight;
            settings.ExportPreviewSideBySide = defaults.ExportPreviewSideBySide;
        }

        if (categories.HasFlag(SettingsCategory.Folders))
        {
            settings.OutputFolder = defaults.OutputFolder;
            settings.LastOpenFolder = defaults.LastOpenFolder;
        }

        if (categories.HasFlag(SettingsCategory.Export))
            settings.Export = CreateDefaultExport();

        if (categories.HasFlag(SettingsCategory.SelectionAspect))
            settings.SelectionAspect = SelectionAspectData.Free();

        // 保存のプリセットは、登録されていない形式のもの（画面に出ないもの）も含めて、すべて消す
        if (categories.HasFlag(SettingsCategory.ExportPresets))
            settings.ExportPresets = new List<ExportPresetData>();

        // フィルターのプリセットも、登録されていないフィルターのものを含めて、すべて消す
        if (categories.HasFlag(SettingsCategory.FilterPresets))
            settings.FilterPresets = new List<FilterPresetData>();
    }

    // ---------------------------------------------------------------- 書き出し・読み込み（設計書 F-17。実装計画書 22-5）

    /// <summary>
    /// 設定をファイルに書き出す（<see cref="SettingsExportFile"/> の形。一時ファイル（{パス}.tmp）に書いてから置き換える）。
    /// ウィンドウの位置と大きさ・保存のダイアログの大きさと比較のしかた・表示の言語は書かない（Q23 ⑤）。
    /// 書けなければ例外（IOException・UnauthorizedAccessException など。呼ぶ側で M36 を出す）
    /// </summary>
    public void ExportTo(AppSettings settings, string path)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrEmpty(path);
        var file = new SettingsExportFile
        {
            OutputFolder = settings.OutputFolder,
            LastOpenFolder = settings.LastOpenFolder,
            Export = settings.Export,
            SelectionAspect = settings.SelectionAspect,
            ExportPresets = settings.ExportPresets,
            FilterPresets = settings.FilterPresets,
        };
        var json = JsonSerializer.Serialize(file, ExportJsonOptions);
        var tempPath = path + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>
    /// 設定の書き出しのファイルを読み、値を検証して返す（設定ファイルを読むときと同じ検証。ファイルに無い項目は既定値）。
    /// webDeza の設定でない・壊れている・新しい版で書き出した・読めない・読み込める項目が無いときは <see cref="SettingsImportException"/>
    /// </summary>
    public SettingsImportResult ImportFrom(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new SettingsImportException(ex.Message, ex);
        }

        var categories = SettingsCategory.None;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty(nameof(SettingsExportFile.Format), out var format)
                || format.ValueKind != JsonValueKind.String
                || !string.Equals(format.GetString(), SettingsExportFile.FormatName, StringComparison.Ordinal)
                || !root.TryGetProperty(nameof(SettingsExportFile.Version), out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out int number)
                || number < 1)
            {
                throw new SettingsImportException(WebDeza.Resources.Strings.SettingsImport_NotSettings);
            }
            if (number > SettingsExportFile.CurrentVersion)
                throw new SettingsImportException(WebDeza.Messages.Format(WebDeza.Resources.Strings.SettingsImport_TooNew, number));

            // ファイルにある（null でない）項目のまとまりだけを、読み込めるものにする
            bool Has(string name) => root.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;
            if (Has(nameof(SettingsExportFile.OutputFolder)) || Has(nameof(SettingsExportFile.LastOpenFolder))) categories |= SettingsCategory.Folders;
            if (Has(nameof(SettingsExportFile.Export))) categories |= SettingsCategory.Export;
            if (Has(nameof(SettingsExportFile.SelectionAspect))) categories |= SettingsCategory.SelectionAspect;
            if (Has(nameof(SettingsExportFile.ExportPresets))) categories |= SettingsCategory.ExportPresets;
            if (Has(nameof(SettingsExportFile.FilterPresets))) categories |= SettingsCategory.FilterPresets;
        }
        catch (JsonException ex)
        {
            throw new SettingsImportException(WebDeza.Resources.Strings.SettingsImport_Broken, ex);
        }
        if (categories == SettingsCategory.None)
            throw new SettingsImportException(WebDeza.Resources.Strings.SettingsImport_NoItems);

        AppSettings settings;
        try
        {
            // 設定ファイルと同じ名前で書いてあるので、設定として読む（ウィンドウ・言語などが書いてあっても、読み込むときに使わない）
            settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            throw new SettingsImportException(WebDeza.Resources.Strings.SettingsImport_Broken, ex);
        }

        var messages = new List<string>();
        Validate(settings, messages); // 出すメッセージは、保存の設定の M25 だけ
        if (!categories.HasFlag(SettingsCategory.Export)) messages.Clear();
        return new SettingsImportResult(settings, categories, messages);
    }

    /// <summary>
    /// 読み込んだ設定（<see cref="ImportFrom"/> の結果）の、選んだまとまりの項目だけを settings に入れる（ファイルには書かない。書くのは呼ぶ側）。
    /// 書き出し・読み込みで扱わないまとまりは無視する。プリセットは今のものに足し、同じ名前（フィルターのプリセットは同じフィルターで同じ名前）は、
    /// 並びの位置を変えずに読み込んだもので上書きする（Q23 ⑥）。上限（100 件）を超える分は足さない
    /// </summary>
    /// <returns>上限を超えて足さなかったプリセットの数</returns>
    public int Import(AppSettings settings, AppSettings imported, SettingsCategory categories)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(imported);
        categories &= SettingsCategories.Transferable;
        int skipped = 0;

        if (categories.HasFlag(SettingsCategory.Folders))
        {
            // フォルダが無くても、そのまま読み込む（出力先は、保存するときに M06）
            settings.OutputFolder = imported.OutputFolder;
            settings.LastOpenFolder = imported.LastOpenFolder;
        }

        if (categories.HasFlag(SettingsCategory.Export))
            settings.Export = imported.Export;

        if (categories.HasFlag(SettingsCategory.SelectionAspect))
            settings.SelectionAspect = imported.SelectionAspect;

        if (categories.HasFlag(SettingsCategory.ExportPresets))
            settings.ExportPresets = MergePresets(settings.ExportPresets, imported.ExportPresets,
                (a, b) => PresetName.Comparer.Equals(a.Name, b.Name), ref skipped);

        if (categories.HasFlag(SettingsCategory.FilterPresets))
            settings.FilterPresets = MergePresets(settings.FilterPresets, imported.FilterPresets,
                (a, b) => string.Equals(a.FilterId, b.FilterId, StringComparison.Ordinal) && PresetName.Comparer.Equals(a.Name, b.Name), ref skipped);

        return skipped;
    }

    /// <summary>プリセットを足す: 同じものは位置を変えずに置き換え、無いものは後ろに足す（上限を超える分は数えるだけ）。新しいリストを返す</summary>
    private static List<T> MergePresets<T>(List<T> current, List<T> incoming, Func<T, T, bool> same, ref int skipped)
    {
        var result = new List<T>(current);
        foreach (var preset in incoming)
        {
            int index = result.FindIndex(p => same(p, preset));
            if (index >= 0) result[index] = preset;
            else if (result.Count < PresetName.MaxCount) result.Add(preset);
            else skipped++;
        }
        return result;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 消せなくてもかまわない（次に書くときに上書きする）
        }
    }

    // ---------------------------------------------------------------- 検証

    /// <summary>
    /// 設定の値を検証して直す。登録されていない形式 Id は JPEG にして M25 を messages に足す。
    /// オプション・上限・背景色・比率が範囲外か読めないときは、その項目を既定値にする
    /// </summary>
    public void Validate(AppSettings settings, IList<string> messages)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(messages);

        var reported = new HashSet<string>(StringComparer.Ordinal); // M25 は形式 Id ごとに 1 回だけ出す

        settings.OutputFolder = NullIfBlank(settings.OutputFolder);
        settings.LastOpenFolder = NullIfBlank(settings.LastOpenFolder);

        settings.Export ??= new ExportSettingsData();
        ValidateExport(settings.Export, reported, messages);

        // 選択範囲の比率: 知らない選び方・範囲外の比率は「自由」
        settings.SelectionAspect = settings.SelectionAspect is { IsValid: true } aspect
            ? aspect.Kind == SelectionAspectData.FixedKind
                ? SelectionAspectData.Fixed(aspect.Width, aspect.Height)
                : new SelectionAspectData { Kind = aspect.Kind }
            : SelectionAspectData.Free();

        // ウィンドウの位置・大きさ: 数値として使えないものは無かったことにする（画面の中に収まるかはウィンドウが確かめる）
        settings.WindowLeft = FiniteOrNull(settings.WindowLeft);
        settings.WindowTop = FiniteOrNull(settings.WindowTop);
        settings.WindowWidth = PositiveOrNull(settings.WindowWidth);
        settings.WindowHeight = PositiveOrNull(settings.WindowHeight);
        settings.ExportDialogWidth = PositiveOrNull(settings.ExportDialogWidth);
        settings.ExportDialogHeight = PositiveOrNull(settings.ExportDialogHeight);

        // 表示の言語: 知らない値は、選んでいないことにする（Windows の表示言語に合わせる。設計書 F-16）
        settings.Language = DisplayLanguage.Normalize(settings.Language);

        // 画面のテーマ: 知らない値は、選んでいないことにする（ダーク。設計書 F-12）
        settings.Theme = DisplayTheme.Normalize(settings.Theme);

        // プリセット（設計書 F-17）
        settings.ExportPresets = ValidateExportPresets(settings.ExportPresets);
        settings.FilterPresets = ValidateFilterPresets(settings.FilterPresets);
    }

    /// <summary>
    /// 保存のプリセットを検証する（設計書 F-17）。名前が規則に合わない・形式の Id が空のものは捨て、
    /// 同じ名前（大文字と小文字は区別しない）は先のものだけ残し、101 件目からは捨てる。
    /// 書き出しのできる登録済みの形式なら、オプションを記述に合わせる（範囲外の値は既定値）。
    /// 登録されていない形式のものは、プラグインを戻したときのためにオプションをそのまま残す（画面には出さない）。
    /// 上限と背景色は、形式によらず、範囲外・読めないときは既定値にする。メッセージは出さない
    /// </summary>
    public List<ExportPresetData> ValidateExportPresets(IEnumerable<ExportPresetData?>? presets)
    {
        var result = new List<ExportPresetData>();
        var names = new HashSet<string>(PresetName.Comparer);
        foreach (var preset in presets ?? [])
        {
            if (result.Count >= PresetName.MaxCount) break;
            if (preset is null || string.IsNullOrEmpty(preset.FormatId)) continue;
            if (PresetName.Normalize(preset.Name) is not { } name || !names.Add(name)) continue;

            preset.Name = name;
            if (FindEncodable(preset.FormatId) is { } format)
                preset.Options = ValidateOptions(preset.Options, format.Encoder!.Options);
            if (preset.SizeLimitKB is < ExportSettingsData.MinSizeLimitKB or > ExportSettingsData.MaxSizeLimitKB)
                preset.SizeLimitKB = ExportSettingsData.DefaultSizeLimitKB;
            preset.Background = ColorText.TryParse(preset.Background, out var color) ? ColorText.Format(color) : DefaultBackground;
            result.Add(preset);
        }
        return result;
    }

    /// <summary>
    /// フィルターのプリセットを検証する（設計書 F-17）。名前が規則に合わない・フィルターの Id が空のものは捨て、
    /// 同じフィルターで同じ名前（大文字と小文字は区別しない）は先のものだけ残し、101 件目からは捨てる。
    /// 登録済みのフィルターなら、値をパラメーターの記述に合わせる（範囲外の値は既定値）。
    /// 登録されていないフィルターのものは、プラグインを戻したときのために値をそのまま残す（画面には出さない）。メッセージは出さない
    /// </summary>
    public List<FilterPresetData> ValidateFilterPresets(IEnumerable<FilterPresetData?>? presets)
    {
        var result = new List<FilterPresetData>();
        var keys = new HashSet<(string FilterId, string Name)>(new FilterPresetKeyComparer());
        foreach (var preset in presets ?? [])
        {
            if (result.Count >= PresetName.MaxCount) break;
            if (preset is null || string.IsNullOrEmpty(preset.FilterId)) continue;
            if (PresetName.Normalize(preset.Name) is not { } name || !keys.Add((preset.FilterId, name))) continue;

            preset.Name = name;
            if (_filters.Find(preset.FilterId) is { } filter)
                preset.Values = ValidateOptions(preset.Values, filter.Parameters);
            result.Add(preset);
        }
        return result;
    }

    /// <summary>フィルターのプリセットの重なりの判定: フィルターの Id は大文字小文字を区別し（FilterRegistry と同じ）、名前は区別しない</summary>
    private sealed class FilterPresetKeyComparer : IEqualityComparer<(string FilterId, string Name)>
    {
        public bool Equals((string FilterId, string Name) x, (string FilterId, string Name) y)
            => string.Equals(x.FilterId, y.FilterId, StringComparison.Ordinal) && PresetName.Comparer.Equals(x.Name, y.Name);

        public int GetHashCode((string FilterId, string Name) key)
            => HashCode.Combine(StringComparer.Ordinal.GetHashCode(key.FilterId), PresetName.Comparer.GetHashCode(key.Name));
    }

    private void ValidateExport(ExportSettingsData export, ISet<string> reported, IList<string> messages)
    {
        // 形式: 書き出しのできる登録済みの形式でなければ JPEG（M25）
        var format = FindEncodable(export.FormatId);
        if (format is null)
        {
            var id = export.FormatId ?? "";
            if (reported.Add(id)) messages.Add(WebDeza.Messages.M25_FormatNotFound(id));
            format = FindEncodable(DefaultFormatId) ?? _formats.Encodable.FirstOrDefault();
            export.FormatId = format?.Id ?? DefaultFormatId;
        }

        // オプション: 書き出しのできる形式はすべて、記述に合う値をそろえる（範囲外の値は既定値）。
        // 登録されていない形式のオプションは、プラグインを戻したときのためにそのまま残す
        var options = new Dictionary<string, ParameterValues?>(StringComparer.Ordinal);
        foreach (var (id, values) in export.FormatOptions ?? new Dictionary<string, ParameterValues?>())
        {
            if (id is not null && values is not null && FindEncodable(id) is null) options[id] = values;
        }
        foreach (var encodable in _formats.Encodable)
        {
            ParameterValues? stored = null;
            export.FormatOptions?.TryGetValue(encodable.Id, out stored);
            options[encodable.Id] = ValidateOptions(stored, encodable.Encoder!.Options);
        }
        export.FormatOptions = options;

        if (export.SizeLimitKB is < ExportSettingsData.MinSizeLimitKB or > ExportSettingsData.MaxSizeLimitKB)
            export.SizeLimitKB = ExportSettingsData.DefaultSizeLimitKB;


        export.Background = ColorText.TryParse(export.Background, out var color)
            ? ColorText.Format(color)
            : DefaultBackground;
    }

    /// <summary>
    /// 記述ごとに値を確かめる。記述に合う値（範囲内・選択肢にある・種類が合う）はそのまま使い、
    /// 合わない値と無い値は既定値にする。記述に無いキーは捨てる
    /// </summary>
    private static ParameterValues ValidateOptions(ParameterValues? stored, IReadOnlyList<ParameterDescriptor> descriptors)
    {
        var result = ParameterValues.Defaults(descriptors);
        if (stored is null) return result;

        foreach (var descriptor in descriptors)
        {
            if (!stored.ContainsKey(descriptor.Key)) continue;
            object raw = stored[descriptor.Key];
            object coerced = descriptor.Coerce(raw);
            if (IsSameValue(descriptor, raw, coerced))
                result = result.With(descriptor.Key, coerced);
        }
        return result;
    }

    /// <summary>Coerce で値が変わらなかったか（丸められた・既定値に置き換えられた値は、範囲外として扱う）</summary>
    private static bool IsSameValue(ParameterDescriptor descriptor, object raw, object coerced)
    {
        if (descriptor.Kind == ParameterKind.Color)
            return raw is string text && string.Equals(text, (string)coerced, StringComparison.OrdinalIgnoreCase);
        return ParameterValues.Empty.With(descriptor.Key, raw) == ParameterValues.Empty.With(descriptor.Key, coerced);
    }


    private IImageFormat? FindEncodable(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var format = _formats.FindById(id);
        return format is { Encoder: not null } && format.Capabilities.HasFlag(FormatCapabilities.Encode) ? format : null;
    }

    private static string? NullIfBlank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static double? FiniteOrNull(double? value) => value is { } v && double.IsFinite(v) ? v : null;

    private static double? PositiveOrNull(double? value) => value is { } v && double.IsFinite(v) && v > 0 ? v : null;
}
