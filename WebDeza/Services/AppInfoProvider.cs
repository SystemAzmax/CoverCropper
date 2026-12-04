using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace WebDeza.Services
{
    /// <summary>
    /// 実行中のアプリのバージョンなどの情報を取得するクラス。
    /// </summary>
    public static class AppInfoProvider
    {
        /// <summary>使用しているソフトウェアのライセンス表示のファイル名。</summary>
        private const string THIRD_PARTY_NOTICES_FILE_NAME = "ThirdPartyNotices.txt";

        /// <summary>使い方ガイド（docs/UserGuide.md、docs/UserGuide_ja.md）のあるフォルダーの URL。</summary>
        /// <remarks>
        /// ガイドは、ソースコードのリポジトリ（CoverCropper。完成後にプライベートにする）ではなく、
        /// ガイド用の公開リポジトリ SystemAzmax/webDeza に置く（設計書 F-15）。
        /// </remarks>
        private const string USER_GUIDE_BASE_URL = "https://github.com/SystemAzmax/webDeza/blob/main/docs";

        /// <summary>GetCurrentPackageFullName が成功したときの戻り値。</summary>
        private const int ERROR_SUCCESS = 0;

        /// <summary>パッケージなしで実行したときに GetCurrentPackageFullName が返す値。</summary>
        private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

        /// <summary>
        /// 使用しているソフトウェアのライセンス表示のファイルのパスを取得します。
        /// ファイルはアプリと同じフォルダーに配置されます。
        /// </summary>
        public static string ThirdPartyNoticesPath =>
            Path.Combine(AppContext.BaseDirectory, THIRD_PARTY_NOTICES_FILE_NAME);

        /// <summary>
        /// 表示言語（日本語なら日本語版、それ以外は英語版）の使い方ガイドの URL を取得します。
        /// </summary>
        public static string UserGuideUrl =>
            AppAboutInfo.CreateUserGuideUrl(USER_GUIDE_BASE_URL, CultureInfo.CurrentUICulture);

        /// <summary>
        /// アプリ名を取得します。
        /// 表示言語が日本語の場合は日本語名、それ以外の場合は英語名を返します。
        /// </summary>
        /// <returns>アプリ名。</returns>
        public static string GetProductName() => AppDisplayName.GetCurrent();

        /// <summary>
        /// アプリのバージョンと、ストア版（パッケージあり）かどうかを取得します。
        /// ストア版は Package.appxmanifest のバージョン、
        /// exe 版はアプリの csproj の Version から作られるアセンブリのバージョンを返します。
        /// </summary>
        /// <returns>バージョンと、ストア版かどうか。</returns>
        public static (Version Version, bool IsPackaged) GetVersion()
        {
            var packageVersion = GetPackageVersion();
            if (packageVersion is not null)
            {
                return (packageVersion, true);
            }

            // exe 版（パッケージなし）では、アセンブリのバージョンを使う
            var assemblyVersion = typeof(AppInfoProvider).Assembly.GetName().Version
                ?? new Version(0, 0, 0, 0);
            return (assemblyVersion, false);
        }

        /// <summary>
        /// 「このアプリについて」の本文を作成します。
        /// </summary>
        /// <returns>アプリ名・バージョン・著作権表記を含む本文。</returns>
        public static string CreateAboutMessage()
        {
            var (version, isPackaged) = GetVersion();
            var copyright = typeof(AppInfoProvider).Assembly
                .GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;

            return AppAboutInfo.CreateMessage(
                GetProductName(),
                version,
                isPackaged,
                copyright);
        }

        /// <summary>
        /// 実行中のパッケージのバージョンを取得します。
        /// パッケージの完全名は「名前_バージョン_アーキテクチャ_リソース ID_発行元 ID」の形のため、
        /// 2 つ目の部分をバージョンとして読み取ります。
        /// </summary>
        /// <returns>パッケージのバージョン。パッケージなしで実行している場合は null。</returns>
        private static Version? GetPackageVersion()
        {
            var length = 0;
            var result = GetCurrentPackageFullName(ref length, null);
            if (result == APPMODEL_ERROR_NO_PACKAGE)
            {
                return null;
            }

            var fullName = new StringBuilder(length);
            if (GetCurrentPackageFullName(ref length, fullName) != ERROR_SUCCESS)
            {
                return null;
            }

            var parts = fullName.ToString().Split('_');
            return parts.Length > 1 && Version.TryParse(parts[1], out var version)
                ? version
                : null;
        }

        /// <summary>
        /// 実行中のパッケージの完全名を取得します（Windows API）。
        /// </summary>
        /// <param name="packageFullNameLength">バッファーの文字数。足りない場合は必要な文字数が入る。</param>
        /// <param name="packageFullName">完全名を受け取るバッファー。文字数を調べるだけの場合は null。</param>
        /// <returns>成功した場合は 0、パッケージなしの場合は 15700。</returns>
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetCurrentPackageFullName(
            ref int packageFullNameLength,
            StringBuilder? packageFullName);
    }
}
