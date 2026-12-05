using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using WebDeza.Composition;
using WebDeza.Core;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Services;
using WebDeza.ViewModels;
using WebDeza.Views;
using WebDeza.Views.Canvas;

namespace WebDeza;

public partial class App : Application
{
    private AppLog? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 最初に、ログの場所（%APPDATA%\webDeza\logs\app.log）を決める。CoverCropper とは別のフォルダ
        var log = new AppLog(AppPaths.GetLogFile(AppInfo.ProductName));
        _log = log;

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) log.Error("AppDomain unhandled exception", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        // 表示の言語は、画面の文字列を作る前に決める。形式のオプションとフィルターのパラメーターの名前は、登録のときの
        // 表示言語で作るので、登録より前に決める。起動中は変えない（設計書 F-16）。設定はこの後で検証して読み直す
        var systemCulture = CultureInfo.CurrentUICulture;
        var settingLanguage = SettingsService.LoadLanguage();
        var language = DisplayLanguage.Resolve(settingLanguage, systemCulture);
        DisplayLanguage.Apply(language);
        log.Write($"Display language: {language} (setting: {settingLanguage ?? "none"}, system: {systemCulture.Name})");

        // 形式・フィルターの登録（足すときは AppModules に 1 行足す）
        var formats = new FormatRegistry();
        var filters = new FilterRegistry();
        var tools = new ToolRegistry();
        AppModules.Register(formats, filters, tools);

        // 設定は形式とフィルターの登録の後に読む（形式 Id とオプション、フィルターのプリセットの検証に使うため）
        var settingsService = new SettingsService(formats, filters);

        var viewModel = new MainViewModel(formats, settingsService, new DialogService(), log, tools, filters);

        // 画面のテーマは、ウィンドウを作る前に当てる（設定で選んだもの。選んでいなければダーク。設計書 F-12）。
        // メニューで選び直したら、その場で切り替える
        DisplayTheme.Apply(this, viewModel.SelectedTheme);
        log.Write($"Theme: {viewModel.SelectedTheme} (setting: {viewModel.Settings.Theme ?? "none"})");
        viewModel.ThemeChangeRequested += (_, theme) => DisplayTheme.Apply(this, theme);

        var window = new MainWindow(viewModel);
        MainWindow = window;
        window.Show();

        // コマンドライン引数で渡されたファイル・フォルダを開く（「送る」や、アイコンへのドロップ。設計書 F-01）
        if (e.Args.Length > 0)
            _ = viewModel.OpenPathsAsync(e.Args);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("Dispatcher unhandled exception", e.Exception);
        Mouse.OverrideCursor = null;
        MessageBox.Show(
            Messages.UnexpectedError(e.Exception.Message, _log?.LogFile ?? ""),
            AppInfoProvider.GetProductName(), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
