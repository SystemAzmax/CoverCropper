using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using WebDeza.Imaging;
using WebDeza.Imaging.Operations;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Mcp.Tools;

/// <summary>画像の情報（open_image などの結果。設計書 F-14）</summary>
/// <param name="Id">画像の ID（ほかのツールで指定する）</param>
/// <param name="Path">元ファイルのフルパス</param>
/// <param name="Width">今の画像の幅（px）</param>
/// <param name="Height">今の画像の高さ（px）</param>
/// <param name="SourceFormat">読んだ形式の ID</param>
/// <param name="HasTransparency">今の画像に透過している画素がある</param>
/// <param name="EditCount">元に戻せる段数</param>
/// <param name="UndoName">元に戻す編集の名前（無ければ null）</param>
/// <param name="RedoName">やり直す編集の名前（無ければ null）</param>
/// <param name="HasUnsavedEdits">最後に保存した後（保存していなければ開いた後）に編集した</param>
public sealed record ImageInfo(
    string Id, string Path, int Width, int Height, string SourceFormat, bool HasTransparency,
    int EditCount, string? UndoName, string? RedoName, bool HasUnsavedEdits)
{
    public static ImageInfo From(StoredImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var history = image.History;
        return new ImageInfo(
            image.Id, image.Path, image.Current.Width, image.Current.Height, image.SourceFormat,
            HasTransparency: !image.Current.IsOpaque,
            history.UndoCount, history.UndoName, history.RedoName, image.HasUnsavedEdits);
    }
}

/// <summary>画像のピクセル座標の矩形（ツールの引数 region。設計書 F-14）</summary>
public sealed record ImageRegion
{
    [Description("左上の x（px。0 が画像の左端）")]
    public required int X { get; init; }

    [Description("左上の y（px。0 が画像の上端）")]
    public required int Y { get; init; }

    [Description("幅（px。1 以上）")]
    public required int Width { get; init; }

    [Description("高さ（px。1 以上）")]
    public required int Height { get; init; }

    /// <summary>
    /// 画像に収まっているかを確かめて、PixelRect にする。region が null なら画像全体。
    /// はみ出す・幅か高さが 0 以下はエラーにする（丸めない）
    /// </summary>
    /// <exception cref="McpException">範囲が正しくない</exception>
    public static PixelRect Resolve(ImageRegion? region, ImageBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (region is null) return new PixelRect(0, 0, image.Width, image.Height);

        if (region.Width <= 0 || region.Height <= 0)
            throw new McpException($"範囲の幅と高さは 1 以上にしてください（幅 {region.Width}・高さ {region.Height}）。");

        // X + Width は int の範囲を超えうるので、long で比べる
        if (region.X < 0 || region.Y < 0
            || (long)region.X + region.Width > image.Width
            || (long)region.Y + region.Height > image.Height)
        {
            throw new McpException(
                $"範囲（x {region.X}・y {region.Y}・幅 {region.Width}・高さ {region.Height}）が、"
                + $"{image.Width}×{image.Height} の画像からはみ出しています。");
        }

        return new PixelRect(region.X, region.Y, region.Width, region.Height);
    }

    public static ImageRegion From(PixelRect rect)
        => new() { X = rect.X, Y = rect.Y, Width = rect.Width, Height = rect.Height };
}

/// <summary>view_image で返した PNG の情報（設計書 F-14）</summary>
/// <param name="ImageId">画像の ID</param>
/// <param name="Region">PNG にした範囲（画像のピクセル座標）</param>
/// <param name="Width">PNG の幅（px）</param>
/// <param name="Height">PNG の高さ（px）</param>
/// <param name="Scale">縮めた倍率（PNG の px ÷ 画像の px。縮めなければ 1）。PNG の座標をこれで割ると、範囲の左上からの画像の座標になる</param>
public sealed record ViewInfo(string ImageId, ImageRegion Region, int Width, int Height, double Scale);

/// <summary>画像を開く・見る・閉じるツール（設計書 F-14・5.12）</summary>
[McpServerToolType]
public sealed class ImageTools(ImageStore store, ImagingCatalog catalog)
{
    /// <summary>view_image の maxSize の範囲と既定値</summary>
    public const int MinViewSize = 64, MaxViewSize = 2048, DefaultViewSize = 1024;

    /// <summary>view_image の PNG に使う形式の ID</summary>
    public const string PngFormatId = "png";

    [McpServerTool(Name = "open_image", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("画像ファイルを開いて（サーバーのメモリに読むだけで、元ファイルは変えない）、画像の情報を返す。返った id をほかのツールで指定する。同時に開けるのは 50 枚まで。")]
    public Task<ImageInfo> OpenImage(
        [Description("画像ファイルの絶対パス（相対パスは使えない）。開ける形式は list_formats で分かる")] string path,
        CancellationToken cancellationToken = default)
        => store.RunAsync(
            () => ImageInfo.From(store.Open(path, cancellationToken)),
            ImageStore.LoadFailedMessage, cancellationToken);

    [McpServerTool(Name = "list_images", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("開いている画像の情報の一覧を、開いた順に返す。")]
    public Task<IReadOnlyList<ImageInfo>> ListImages(CancellationToken cancellationToken = default)
        => store.RunAsync<IReadOnlyList<ImageInfo>>(
            () => store.All.Select(ImageInfo.From).ToArray(), null, cancellationToken);

    [McpServerTool(Name = "view_image", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("開いている画像の今の状態を、PNG の画像で返す。長辺が maxSize を超えるときだけ縮める（拡大はしない）。あわせて、PNG にした範囲・PNG の大きさ・縮めた倍率を JSON で返す。")]
    public Task<CallToolResult> ViewImage(
        [Description("画像の ID")] string imageId,
        [Description("PNG の長辺の最大（px。64〜2048）")] int maxSize = DefaultViewSize,
        [Description("PNG にする範囲（画像のピクセル座標）。省略すると画像全体")] ImageRegion? region = null,
        CancellationToken cancellationToken = default)
    {
        if (maxSize is < MinViewSize or > MaxViewSize)
            throw new McpException($"maxSize は {MinViewSize}〜{MaxViewSize} で指定してください（指定された値: {maxSize}）。");

        return store.RunAsync(() =>
        {
            var image = store.Get(imageId).Current;
            var rect = ImageRegion.Resolve(region, image);
            var (width, height, scale) = FitWithin(rect.Width, rect.Height, maxSize);

            var view = Resize.Apply(Crop.Apply(image, rect, cancellationToken), width, height, cancellationToken);
            byte[] png = EncodePng(view, cancellationToken);
            var info = new ViewInfo(imageId, ImageRegion.From(rect), width, height, scale);

            return new CallToolResult
            {
                Content =
                [
                    ImageContentBlock.FromBytes(png, "image/png"),
                    new TextContentBlock { Text = JsonSerializer.Serialize(info, McpJson.Options) },
                ],
            };
        }, detail => $"画像を表示できませんでした。（{detail}）", cancellationToken);
    }

    [McpServerTool(Name = "close_image", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像を閉じる（サーバーのメモリから消す）。保存していない編集があっても、確かめずに閉じる。閉じた画像の ID は、もう使えない。")]
    public Task CloseImage([Description("画像の ID")] string imageId, CancellationToken cancellationToken = default)
        => store.RunAsync(() =>
        {
            store.Close(imageId);
            return true;
        }, null, cancellationToken);

    /// <summary>
    /// 長辺が maxSize 以下になる大きさと倍率。収まっていれば、そのままの大きさと倍率 1（拡大はしない）。
    /// 縮めるときは、長辺をちょうど maxSize にし、短辺は四捨五入する（1 px 以上）
    /// </summary>
    public static (int Width, int Height, double Scale) FitWithin(int width, int height, int maxSize)
    {
        int longSide = Math.Max(width, height);
        if (longSide <= maxSize) return (width, height, 1.0);

        double scale = (double)maxSize / longSide;
        int Shrink(int size) => size == longSide
            ? maxSize
            : Math.Max(1, (int)Math.Round(size * scale, MidpointRounding.AwayFromZero));
        return (Shrink(width), Shrink(height), scale);
    }

    /// <summary>形式レジストリの PNG のエンコーダーで、既定のオプションでエンコードする（WIC を直接呼ばない。設計書 5.2）</summary>
    private byte[] EncodePng(ImageBuffer image, CancellationToken cancellationToken)
    {
        var encoder = catalog.Formats.FindById(PngFormatId)?.Encoder
            ?? throw new McpException("PNG の形式が登録されていないため、画像を返せません。");

        using var stream = new MemoryStream();
        encoder.Encode(image, ParameterValues.Defaults(encoder.Options), stream, cancellationToken);
        return stream.ToArray();
    }
}
