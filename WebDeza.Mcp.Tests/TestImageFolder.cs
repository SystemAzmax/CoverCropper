using WebDeza.Imaging;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Mcp.Tests;

/// <summary>テストの画像を作る一時フォルダ。テストの後に、フォルダごと消す</summary>
public sealed class TestImageFolder : IDisposable
{
    public TestImageFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "webDeza.Mcp.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    /// <summary>フォルダのフルパス</summary>
    public string Path { get; }

    /// <summary>
    /// 画素の値で位置が分かる画像（B = x mod 256、G = y mod 256、R = 128）。
    /// transparentLeft なら、左半分のアルファを 0 にする
    /// </summary>
    public static ImageBuffer Pattern(int width, int height, bool transparentLeft = false)
    {
        var pixels = new byte[ImageBuffer.GetByteLength(width, height)];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                pixels[i] = (byte)(x % 256);
                pixels[i + 1] = (byte)(y % 256);
                pixels[i + 2] = 128;
                pixels[i + 3] = transparentLeft && x < width / 2 ? (byte)0 : (byte)255;
            }
        }
        return ImageBuffer.Create(width, height, pixels);
    }

    /// <summary>画像を、形式の既定のオプションでファイルにする。フルパスを返す</summary>
    public string Write(ImagingCatalog catalog, string fileName, ImageBuffer image, string formatId = "png")
    {
        var encoder = catalog.Formats.FindById(formatId)!.Encoder!;
        string path = System.IO.Path.Combine(Path, fileName);
        using var stream = File.Create(path);
        encoder.Encode(image, ParameterValues.Defaults(encoder.Options), stream, CancellationToken.None);
        return path;
    }

    /// <summary>ファイルに中身を書く（画像でないファイルを作る）。フルパスを返す</summary>
    public string WriteText(string fileName, string text)
    {
        string path = System.IO.Path.Combine(Path, fileName);
        File.WriteAllText(path, text);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // 消せなくても、テストの結果には関係しない（一時フォルダなので、いずれ消える）
        }
    }
}
