using System.IO;
using System.Text;
using System.Xml.Linq;
using WebDeza.Services;

namespace WebDeza.Tests.Services;

/// <summary>
/// ライセンス表示のファイル（WebDeza/ThirdPartyNotices.txt。設計書 F-15・実装計画書 20-2）の決まり。
/// ファイルは tools/notices/build-notices.sh で作る。パッケージを更新して作り直し忘れたときに気づけるように、
/// csproj のパッケージのバージョンと見比べる
/// </summary>
public class ThirdPartyNoticesTests
{
    private static readonly byte[] Bytes = File.ReadAllBytes(AppInfoProvider.ThirdPartyNoticesPath);

    private static string Text => new UTF8Encoding(false).GetString(Bytes, 3, Bytes.Length - 3);

    [Fact]
    public void File_IsUtf8WithBomAndCrlf()
    {
        // メモ帳で開くため（StoreReleaseKit の「ライセンス情報のファイル」）
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, Bytes[..3]);
        Assert.DoesNotMatch(@"(?<!\r)\n", Text);
    }

    [Fact]
    public void File_ListsEveryPackageOfTheAppWithItsVersion()
    {
        // webDeza の配布物に入るサードパーティのソフトウェアは、webDeza の csproj の PackageReference だけ
        // （.NET と WPF のランタイムは配布物に入らない。自分のプロジェクトの参照先にはパッケージが無い）
        var csproj = XDocument.Load(FindRepoFile("WebDeza", "WebDeza.csproj"));
        var packages = csproj.Descendants("PackageReference")
            .Select(e => ((string)e.Attribute("Include")!, (string)e.Attribute("Version")!)).ToList();

        Assert.NotEmpty(packages);
        Assert.All(packages, p => Assert.Contains($"({p.Item1} {p.Item2})", Text));
    }

    /// <summary>テストの出力フォルダから上へたどって、リポジトリのファイルを探す</summary>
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
