using ModelContextProtocol;
using WebDeza.Imaging;
using WebDeza.Imaging.Editing;
using WebDeza.Imaging.Formats;

namespace WebDeza.Mcp;

/// <summary>
/// MCP サーバーで開いている画像（設計書 F-14・5.12）。画像は ID（img1・img2…）で指し、ID は使い回さない。
/// 操作は 1 つずつ順番に行う。読み書きは RunAsync の中で行うこと（重い計算も、その中で行う）。
/// </summary>
public sealed class ImageStore
{
    /// <summary>同時に開ける枚数（webDeza と同じ。F-01）</summary>
    public const int MaxImages = 50;

    /// <summary>M01（webDeza と同じ文）</summary>
    public static string UnsupportedFormatMessage => UnsupportedImageFormatException.DefaultMessage;

    /// <summary>M02・M07・M28 の詳細に入れる、メモリが足りないときの文（webDeza と同じ）</summary>
    public const string OutOfMemoryDetail = "メモリが不足しています";

    private readonly FormatRegistry _formats;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<StoredImage> _images = new();
    private int _lastNumber;

    public ImageStore(FormatRegistry formats)
    {
        ArgumentNullException.ThrowIfNull(formats);
        _formats = formats;
    }

    /// <summary>M02（webDeza と同じ文）</summary>
    public static string LoadFailedMessage(string detail) => $"画像を読み込めませんでした。（{detail}）";

    /// <summary>
    /// ほかの操作が終わるのを待ってから action を行う。
    /// action が投げた例外のうち、McpException と取り消し以外は、failureMessage で日本語の文にして McpException にする
    /// （ツールのエラーとして、理由が MCP クライアントに伝わるようにする。SDK はほかの例外の文を返さないため）
    /// </summary>
    /// <param name="action">行う操作</param>
    /// <param name="failureMessage">例外の文（メモリ不足なら OutOfMemoryDetail）から、エラーの文を作る。null なら例外の文のまま</param>
    /// <param name="cancellationToken">取り消し</param>
    public async Task<T> RunAsync<T>(Func<T> action, Func<string, string>? failureMessage,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is not McpException and not OperationCanceledException)
        {
            string detail = ex is OutOfMemoryException ? OutOfMemoryDetail : ex.Message;
            throw new McpException(failureMessage?.Invoke(detail) ?? detail, ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>開いている画像（開いた順）。RunAsync の中で使う</summary>
    public IReadOnlyList<StoredImage> All
    {
        get
        {
            EnsureInside();
            return _images.ToArray();
        }
    }

    /// <summary>
    /// 画像を開く。元ファイルは FormatRegistry.Decode で読み取り専用で開き、読み終えたらすぐ閉じる。
    /// 同じファイルをもう一度開いたときは、別の ID の画像になる。RunAsync の中で使う
    /// </summary>
    /// <exception cref="McpException">
    /// 絶対パスでない・同時に開ける枚数を超える・対応していない形式（M01。要るものがあれば M21 を続ける）・ファイルが無い（M02）
    /// </exception>
    public StoredImage Open(string path, CancellationToken cancellationToken = default)
    {
        EnsureInside();
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new McpException($"パスは絶対パスで指定してください（例: C:\\Images\\photo.jpg）。指定されたパス: {path}");

        if (_images.Count >= MaxImages)
            throw new McpException($"同時に開けるのは {MaxImages} 枚までです。close_image で閉じてから開いてください。");

        string fullPath = Path.GetFullPath(path);
        if (!_formats.CanDecode(fullPath)) throw new McpException(UnsupportedFormatMessage);
        if (!File.Exists(fullPath)) throw new McpException(LoadFailedMessage($"ファイルが見つかりません: {fullPath}"));

        DecodedImage decoded;
        try
        {
            decoded = _formats.Decode(fullPath, cancellationToken);
        }
        catch (UnsupportedImageFormatException ex)
        {
            // 拡張子は対応していても、中身が読めない・OS のコーデック（拡張機能）が無い
            throw new McpException(ex.Requirement is { } requirement
                ? $"{UnsupportedFormatMessage}\nこの形式を読むには {requirement} が必要です。"
                : UnsupportedFormatMessage, ex);
        }
        catch (NotSupportedException ex)
        {
            throw new McpException(UnsupportedFormatMessage, ex);
        }

        var image = new StoredImage($"img{++_lastNumber}", fullPath, decoded.FormatId, new ImageHistory(decoded.Image));
        _images.Add(image);
        return image;
    }

    /// <summary>ID で画像を探す。RunAsync の中で使う</summary>
    /// <exception cref="McpException">その ID の画像が開いていない</exception>
    public StoredImage Get(string id)
    {
        EnsureInside();
        return _images.Find(i => string.Equals(i.Id, id, StringComparison.Ordinal))
            ?? throw new McpException($"画像「{id}」は開いていません。list_images で、開いている画像の ID を確かめてください。");
    }

    /// <summary>画像を閉じる（保存していない編集があっても確かめない）。RunAsync の中で使う</summary>
    /// <exception cref="McpException">その ID の画像が開いていない</exception>
    public void Close(string id) => _images.Remove(Get(id));

    private void EnsureInside()
    {
        if (_gate.CurrentCount != 0)
            throw new InvalidOperationException("ImageStore の画像は、RunAsync の中で使ってください。");
    }
}

/// <summary>開いている画像 1 枚（設計書 5.12）</summary>
public sealed class StoredImage
{
    internal StoredImage(string id, string path, string sourceFormat, ImageHistory history)
    {
        Id = id;
        Path = path;
        SourceFormat = sourceFormat;
        History = history;
        SavedStateId = history.StateId;
    }

    /// <summary>ID（img1・img2…）</summary>
    public string Id { get; }

    /// <summary>元ファイルのフルパス</summary>
    public string Path { get; }

    /// <summary>読んだ形式の ID</summary>
    public string SourceFormat { get; }

    /// <summary>画像の履歴（今の画像は History.Current）</summary>
    public ImageHistory History { get; }

    /// <summary>最後に保存した時点の History.StateId（開いた時点は、開いた状態）</summary>
    public long SavedStateId { get; set; }

    /// <summary>最後に保存した後に編集したか（webDeza の HasUnexportedEdits と同じ考え方。F-07）</summary>
    public bool HasUnsavedEdits => History.StateId != SavedStateId;

    /// <summary>今の画像</summary>
    public ImageBuffer Current => History.Current;
}
