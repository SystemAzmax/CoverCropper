using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using WebDeza.Core;
using WebDeza.Imaging;
using WebDeza.Imaging.Editing;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.IO;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Mcp.Tools;

/// <summary>estimate_size の結果（設計書 F-14）</summary>
/// <param name="Bytes">保存したときのファイルのサイズ（バイト）。同じ画像・同じ引数の save_image のファイルと一致する</param>
/// <param name="Format">形式の ID</param>
/// <param name="Options">使ったオプション（省略したキーは既定値、範囲外は丸めた値、上限を指定したときは探した値）</param>
/// <param name="FitsSizeLimit">上限に収まったか（上限を指定しなければ true。false なら、いちばん低い品質でも上限を超える）</param>
public sealed record SizeEstimate(long Bytes, string Format, IReadOnlyDictionary<string, object> Options, bool FitsSizeLimit);

/// <summary>save_image の結果（設計書 F-14）</summary>
/// <param name="Path">保存したファイルのフルパス</param>
/// <param name="Bytes">保存したファイルのサイズ（バイト）</param>
/// <param name="Format">形式の ID</param>
/// <param name="Options">使ったオプション</param>
/// <param name="FitsSizeLimit">上限に収まったか（false なら、いちばん低い品質で保存した）</param>
/// <param name="Image">保存した後の画像の情報（hasUnsavedEdits が false になる）</param>
public sealed record SaveResult(
    string Path, long Bytes, string Format, IReadOnlyDictionary<string, object> Options, bool FitsSizeLimit, ImageInfo Image);

/// <summary>
/// 保存のツール（設計書 F-14・5.12）。webDeza の保存（F-10）と同じく、ExportRenderer.Render → ExportEncoder.Encode
/// → SafeFileWriter.Write で書く。既にあるファイルと、開いている画像の元ファイルには書かない
/// </summary>
[McpServerToolType]
public sealed class SaveTools(ImageStore store, ImagingCatalog catalog, TimeProvider time)
{
    /// <summary>背景色の既定値（白）</summary>
    public static readonly RgbColor DefaultBackground = new(255, 255, 255);

    /// <summary>M07（webDeza と同じ文）</summary>
    public static string SaveFailedMessage(string detail) => $"保存に失敗しました。（{detail}）";

    [McpServerTool(Name = "estimate_size", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("開いている画像を保存したときのファイルのサイズ（バイト）を、ファイルに書かずに計算する。引数は save_image と同じで、同じ画像・同じ引数なら save_image のファイルのサイズと一致する。maxBytes を指定すると、上限に収まるいちばん高い品質を探し、その値を結果のオプションに返す。")]
    public Task<SizeEstimate> EstimateSize(
        [Description("画像の ID")] string imageId,
        [Description("形式の ID（list_formats の id。保存できる形式だけ）")] string format,
        [Description("形式のオプション（キー → 値。list_formats の options）。省略したキーは既定値")] IReadOnlyDictionary<string, JsonElement>? options = null,
        [Description("ファイルサイズの上限（バイト。1 以上）。list_formats の sizeTuningOption がある形式だけ")] long? maxBytes = null,
        [Description("透過を保てない形式で、透過部分を塗る色（#RRGGBB）。省略すると白")] string? background = null,
        CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            var target = ResolveFormat(format);
            var encoded = Encode(image.Current, target, options, maxBytes, background, cancellationToken);
            return new SizeEstimate(encoded.Bytes.LongLength, target.Id,
                CatalogInfo.ToDictionary(encoded.UsedOptions, target.Encoder!.Options), encoded.FitsSizeLimit);
        }, detail => $"保存したときのサイズを計算できませんでした。（{detail}）", cancellationToken);

    [McpServerTool(Name = "save_image", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像の今の状態を、新しいファイルに保存する。既にあるファイルと、開いている画像の元ファイルには書かない（上書きしない）。outputPath か outputFolder のどちらか一方を指定する。outputFolder のときのファイル名は「元の名前_yyyyMMdd_HHmmss.拡張子」（同じ名前があれば _2…）。")]
    public Task<SaveResult> SaveImage(
        [Description("画像の ID")] string imageId,
        [Description("保存するファイルの絶対パス。拡張子は形式の拡張子のどれか")] string? outputPath = null,
        [Description("保存するフォルダの絶対パス（ファイル名は自動で付ける）")] string? outputFolder = null,
        [Description("形式の ID（list_formats の id）。省略すると outputPath の拡張子から決める（outputFolder のときは省略できない）")] string? format = null,
        [Description("形式のオプション（キー → 値。list_formats の options）。省略したキーは既定値")] IReadOnlyDictionary<string, JsonElement>? options = null,
        [Description("ファイルサイズの上限（バイト。1 以上）。list_formats の sizeTuningOption がある形式だけ。収まらないときは、いちばん低い品質で保存し、fitsSizeLimit が false になる")] long? maxBytes = null,
        [Description("透過を保てない形式で、透過部分を塗る色（#RRGGBB）。省略すると白")] string? background = null,
        CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            if ((outputPath is null) == (outputFolder is null))
                throw new McpException("outputPath か outputFolder の、どちらか一方を指定してください。");

            var protectedPaths = store.All.Select(i => i.Path).ToArray();
            IImageFormat target;
            string? fullPath = null, folder = null;
            if (outputPath is not null)
            {
                fullPath = RequireAbsolute(outputPath, "outputPath");
                target = format is null ? FormatFromExtension(fullPath) : ResolveFormat(format);
                string extension = Path.GetExtension(fullPath);
                if (!target.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    throw new McpException(
                        $"outputPath の拡張子（{extension}）が、形式「{target.DisplayName}」（{target.Id}）の拡張子"
                        + $"（{string.Join("・", target.Extensions)}）と合いません。");
                }
                RequireFolder(Path.GetDirectoryName(fullPath)!);
                if (protectedPaths.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
                    throw new McpException($"開いている画像の元ファイルには保存できません: {fullPath}");
                if (File.Exists(fullPath) || Directory.Exists(fullPath))
                    throw new McpException($"ファイルが既にあります（上書きしません）: {fullPath}");
            }
            else
            {
                folder = RequireAbsolute(outputFolder!, "outputFolder");
                if (format is null)
                    throw new McpException("outputFolder に保存するときは、format（形式の ID）を指定してください。");
                target = ResolveFormat(format);
                RequireFolder(folder);
            }

            var encoded = Encode(image.Current, target, options, maxBytes, background, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // outputFolder のときのファイル名は、書く直前に決める（同じ名前のファイルを避ける。webDeza と同じ OutputFileNamer）
            string path = fullPath ?? Path.GetFullPath(new OutputFileNamer().CreatePath(
                folder!, image.Path, time.GetLocalNow().DateTime, target.Extensions[0]));

            // 書くのは、必ず ExportEncoder が作ったバイト列（estimate_size のサイズと一致させるため）
            SafeFileWriter.Write(path, encoded.Bytes, protectedPaths);
            image.SavedStateId = image.History.StateId;

            return new SaveResult(path, encoded.Bytes.LongLength, target.Id,
                CatalogInfo.ToDictionary(encoded.UsedOptions, target.Encoder!.Options), encoded.FitsSizeLimit,
                ImageInfo.From(image));
        }, SaveFailedMessage, cancellationToken);

    /// <summary>
    /// 保存する画像を作り、メモリ上にエンコードする（webDeza の ExportService.Encode と同じ処理）。
    /// オプション・上限・背景色は、ここで確かめる
    /// </summary>
    private EncodedImage Encode(ImageBuffer image, IImageFormat format, IReadOnlyDictionary<string, JsonElement>? options,
        long? maxBytes, string? background, CancellationToken cancellationToken)
    {
        var encoder = format.Encoder!;
        var values = CatalogInfo.ReadValues(encoder.Options, options, $"形式「{format.DisplayName}」のオプション");

        if (maxBytes is { } limit)
        {
            if (encoder.SizeTuning is null)
            {
                throw new McpException(
                    $"形式「{format.DisplayName}」（{format.Id}）は、ファイルサイズの上限（maxBytes）を使えません。"
                    + "list_formats で sizeTuningOption がある形式だけに指定してください。");
            }
            if (limit < 1) throw new McpException($"maxBytes は 1 以上で指定してください（指定された値: {limit}）。");
        }

        var settings = new ExportSettings(format.Id, new Dictionary<string, ParameterValues> { [format.Id] = values },
            maxBytes, ParseBackground(background));
        var exportImage = ExportRenderer.Render(image, settings, format.Capabilities.HasFlag(FormatCapabilities.Alpha),
            cancellationToken);
        return new ExportEncoder(catalog.Formats).Encode(exportImage, settings, cancellationToken);
    }

    /// <summary>形式の ID から、保存できる形式を探す</summary>
    /// <exception cref="McpException">無い・保存できない形式</exception>
    private IImageFormat ResolveFormat(string formatId)
    {
        var format = catalog.Formats.FindById(formatId)
            ?? throw new McpException($"形式「{formatId}」はありません。list_formats で、形式の ID を確かめてください。");
        return IsEncodable(format)
            ? format
            : throw new McpException(
                $"形式「{format.DisplayName}」（{format.Id}）では保存できません。list_formats で canSave が true の形式を指定してください。");
    }

    /// <summary>outputPath の拡張子から、保存できる形式を探す</summary>
    private IImageFormat FormatFromExtension(string path)
    {
        string extension = Path.GetExtension(path);
        var format = catalog.Formats.FindByExtension(extension);
        if (format is null || !IsEncodable(format))
        {
            throw new McpException(
                $"拡張子「{extension}」から、保存できる形式を決められません。format（形式の ID）を指定するか、保存できる形式の拡張子にしてください。");
        }
        return format;
    }

    private static bool IsEncodable(IImageFormat format)
        => format.Capabilities.HasFlag(FormatCapabilities.Encode) && format.Encoder is not null && format.Extensions.Count > 0;

    private static string RequireAbsolute(string path, string name)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new McpException($"{name} は絶対パスで指定してください。指定されたパス: {path}");
        return Path.GetFullPath(path);
    }

    private static void RequireFolder(string folder)
    {
        if (!Directory.Exists(folder)) throw new McpException($"保存先のフォルダがありません: {folder}");
    }

    /// <summary>背景色（#RRGGBB）を読む。null なら白</summary>
    private static RgbColor ParseBackground(string? background)
    {
        if (background is null) return DefaultBackground;
        if (background.Length == 7 && background[0] == '#'
            && int.TryParse(background.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            return new RgbColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }
        throw new McpException($"background は #RRGGBB の形の色（16 進 6 桁。例: #FFFFFF）で指定してください（指定された値: {background}）。");
    }
}
