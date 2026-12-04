using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using WebDeza.Imaging;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Geometry;

namespace WebDeza.Mcp.Tools;

/// <summary>apply_filter の結果（設計書 F-14）</summary>
/// <param name="Image">かけた後の画像の情報</param>
/// <param name="FilterId">かけたフィルターの ID</param>
/// <param name="Parameters">使ったパラメーター（省略したキーは既定値、範囲外の数値は丸めた値）</param>
public sealed record FilterResult(ImageInfo Image, string FilterId, IReadOnlyDictionary<string, object> Parameters);

/// <summary>
/// 画像を編集するツール（設計書 F-14・5.12）。1 回の呼び出しが、webDeza の 1 回の確定（ImageHistory.Push）に当たり、
/// 名前は webDeza の「元に戻す: …」と同じにする。画像が変わらない編集（既定値のフィルター・画像全体の切り抜き・
/// 今と同じ大きさ）は、webDeza と同じく履歴に積まない。引数の誤りは、画像を変えずにエラーにする
/// </summary>
[McpServerToolType]
public sealed class EditTools(ImageStore store, ImagingCatalog catalog)
{
    /// <summary>画像サイズの幅と高さの最大（webDeza の画像サイズのダイアログと同じ。F-05）</summary>
    public const int MaxSide = 30000;

    // 元に戻す・やり直しの名前（webDeza のメニューと同じ）
    public const string CropEditName = "切り抜き";
    public const string RotateRightEditName = "右に 90° 回転";
    public const string RotateLeftEditName = "左に 90° 回転";
    public const string FlipHorizontalEditName = "左右反転";
    public const string FlipVerticalEditName = "上下反転";
    public const string ResizeEditName = "画像サイズの変更";

    /// <summary>transform の operation と、向き・名前</summary>
    private static readonly IReadOnlyDictionary<string, (ImageOrientation Orientation, string Name)> Transforms =
        new Dictionary<string, (ImageOrientation, string)>(StringComparer.Ordinal)
        {
            ["rotate-right"] = (new ImageOrientation(90, false), RotateRightEditName),
            ["rotate-left"] = (new ImageOrientation(270, false), RotateLeftEditName),
            // 設計書 5.7: 左右反転は (0, true)、上下反転は (180, true)
            ["flip-horizontal"] = (new ImageOrientation(0, true), FlipHorizontalEditName),
            ["flip-vertical"] = (new ImageOrientation(180, true), FlipVerticalEditName),
        };

    /// <summary>M28（webDeza と同じ文）</summary>
    public static string EditFailedMessage(string detail) => $"編集できませんでした。（{detail}）";

    [McpServerTool(Name = "apply_filter", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像の全体か範囲に、フィルターをかける（元に戻せる。元ファイルは変えない）。フィルターの ID とパラメーターは list_filters で分かる。省略したパラメーターは既定値、範囲外の数値は範囲に丸め、使った値を結果に返す。記述に無いキー・種類に合わない値はエラー。")]
    public Task<FilterResult> ApplyFilter(
        [Description("画像の ID")] string imageId,
        [Description("フィルターの ID（list_filters の id）")] string filterId,
        [Description("パラメーター（キー → 値）。省略したキーは既定値")] IReadOnlyDictionary<string, JsonElement>? parameters = null,
        [Description("かける範囲（画像のピクセル座標）。省略すると画像全体")] ImageRegion? region = null,
        CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            var filter = catalog.Filters.Find(filterId)
                ?? throw new McpException($"フィルター「{filterId}」はありません。list_filters で、フィルターの ID を確かめてください。");
            var values = CatalogInfo.ReadValues(filter.Parameters, parameters, $"フィルター「{filter.DisplayName}」");
            PixelRect? rect = region is null ? null : ImageRegion.Resolve(region, image.Current);

            var next = RegionFilter.Apply(image.Current, rect, filter, values, FilterContext.ForExport(cancellationToken));
            Commit(image, filter.DisplayName, next, rect);
            return new FilterResult(ImageInfo.From(image), filter.Id, CatalogInfo.ToDictionary(values, filter.Parameters));
        }, EditFailedMessage, cancellationToken);

    [McpServerTool(Name = "crop", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像を、範囲の大きさに切り抜く（元に戻せる。元ファイルは変えない）。")]
    public Task<ImageInfo> Crop(
        [Description("画像の ID")] string imageId,
        [Description("切り抜く範囲（画像のピクセル座標）")] ImageRegion region,
        CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            if (region is null) throw new McpException("切り抜く範囲（region）を指定してください。");
            var rect = ImageRegion.Resolve(region, image.Current);

            Commit(image, CropEditName, Imaging.Operations.Crop.Apply(image.Current, rect, cancellationToken), null);
            return ImageInfo.From(image);
        }, EditFailedMessage, cancellationToken);

    [McpServerTool(Name = "transform", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像を、90° 回転または反転する（元に戻せる。元ファイルは変えない）。")]
    public Task<ImageInfo> Transform(
        [Description("画像の ID")] string imageId,
        [Description("rotate-right（右に 90°）・rotate-left（左に 90°）・flip-horizontal（左右反転）・flip-vertical（上下反転）のどれか")] string operation,
        CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            if (operation is null || !Transforms.TryGetValue(operation, out var transform))
            {
                throw new McpException(
                    $"operation は {string.Join("・", Transforms.Keys)} のどれかで指定してください（指定された値: {operation}）。");
            }

            Commit(image, transform.Name, Orientation.Apply(image.Current, transform.Orientation, cancellationToken), null);
            return ImageInfo.From(image);
        }, EditFailedMessage, cancellationToken);

    [McpServerTool(Name = "resize", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像の大きさを、幅と高さ（px）に変える（元に戻せる。元ファイルは変えない）。縦横比は保たないので、保つときは幅と高さを計算して指定する。補間は Lanczos3。")]
    public Task<ImageInfo> Resize(
        [Description("画像の ID")] string imageId,
        [Description("幅（px。1〜30000）")] int width,
        [Description("高さ（px。1〜30000）")] int height,
        CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            if (width is < 1 or > MaxSide || height is < 1 or > MaxSide)
            {
                throw new McpException(
                    $"幅と高さは 1〜{MaxSide} px で指定してください（幅 {width}・高さ {height}）。");
            }
            if ((long)width * height > Array.MaxLength / 4)
                throw new McpException($"画像が大きすぎます（{width}×{height}。幅 × 高さが上限を超えます）。");

            Commit(image, ResizeEditName, Imaging.Operations.Resize.Apply(image.Current, width, height, cancellationToken), null);
            return ImageInfo.From(image);
        }, EditFailedMessage, cancellationToken);

    [McpServerTool(Name = "undo", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像の編集を 1 段元に戻す。元に戻せる編集が無いときはエラー。")]
    public Task<ImageInfo> Undo([Description("画像の ID")] string imageId, CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            if (!image.History.CanUndo) throw new McpException("元に戻せる編集がありません。");
            image.History.Undo();
            return ImageInfo.From(image);
        }, EditFailedMessage, cancellationToken);

    [McpServerTool(Name = "redo", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("undo で元に戻した編集を 1 段やり直す。やり直せる編集が無いときはエラー。")]
    public Task<ImageInfo> Redo([Description("画像の ID")] string imageId, CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            var image = store.Get(imageId);
            if (!image.History.CanRedo) throw new McpException("やり直せる編集がありません。");
            image.History.Redo();
            return ImageInfo.From(image);
        }, EditFailedMessage, cancellationToken);

    /// <summary>
    /// 編集を確定して履歴に積む。画像が変わらなかったとき（処理が入力をそのまま返したとき）は積まない。
    /// changedRegion は、大きさが変わらず一部だけが変わるときの範囲（履歴がその範囲だけを持つ）
    /// </summary>
    private static void Commit(StoredImage image, string name, ImageBuffer next, PixelRect? changedRegion)
    {
        if (ReferenceEquals(next, image.Current)) return;
        image.History.Push(name, next, changedRegion);
    }
}
