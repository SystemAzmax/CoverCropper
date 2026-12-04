# CoverCropper（表紙画像の簡易切り抜きツール）のコード説明

ホームページの表紙画像を作る小さな WPF アプリ。画像を読み込んで比率を保ったまま自動でリサイズし、1024×768 の枠を動かして切り抜き、JPEG（品質 85）で保存する。画像処理は共通エンジン（WebDeza.Imaging）に任せ、このプロジェクトは「CoverCropper の決まり」（サイズ・形式・白背景）を当てはめるだけ。

MVVM の最小構成として読みやすいので、新しい小さな WPF アプリを作るときのお手本にもなる。

| 項目 | 内容 |
|---|---|
| 種類 | WPF アプリ（`WinExe`・`net10.0-windows`・x64） |
| 参照 | WebDeza.Imaging・WebDeza.Imaging.Wic・WebDeza.Core、NuGet: CommunityToolkit.Mvvm |
| 設定・ログ | `%APPDATA%\CoverCropper\settings.json`・`logs\app.log` |
| 関連する設計書 | `CoverCropper/doc/CoverCropper_設計書.md`、webDeza 設計書の 3 章・5.5 |

## 1. フォルダとファイル

| パス | 内容 |
|---|---|
| `App.xaml(.cs)` | 起動。例外ハンドラーの登録、サービスと ViewModel の組み立て（手書きの DI）、コマンドライン引数の処理 |
| `AppConstants.cs` | 固定値（1024×768・品質 85・矢印キーの移動量・対応拡張子）。**出力の大きさや品質を変えるならここだけ** |
| `Messages.cs` | 画面に出すメッセージ（設計書 3.3 の M01〜M08） |
| `Models/AppSettings.cs` | 設定（保存先フォルダ・前回のフォルダ・ウィンドウ位置） |
| `Models/CropState.cs` | 読み込んだ画像の情報（元の大きさ・リサイズ後の大きさ）。`record` |
| `Services/` | 処理の部品（インターフェース + 実装） |
| `ViewModels/MainViewModel.cs` | 画面の状態とコマンド |
| `Views/MainWindow.xaml(.cs)` | メインウィンドウ。D&D・キー操作・ウィンドウ位置の保存と復元 |
| `Views/Controls/CropCanvas.cs` | 画像と切り抜き枠を描き、ドラッグで枠を動かす自作コントロール |
| `Assets/AppIcon.ico` | アイコン（`tools/IconGenerator` で作る） |
| `doc/` | 設計書（csproj で `None Remove` してビルドから外している） |

## 2. 全体の流れ

```
[開く / D&D / 引数] ─▶ MainViewModel.LoadAsync
     Task.Run の中で:
       ImageLoader.Load      … FormatRegistry.Decode → 向きを直す → 白背景で Flatten → Bgr24
       ImageResizer.CalculateSize / Resize … 横 1024 基準（縦が 768 未満なら縦 768 基準）、Lanczos3
     UI スレッドで: ResizedImage・Current を更新、枠を中央へ

[ドラッグ / 矢印キー] ─▶ CropX・CropY を ImageCropper.Clamp で画像内に収める

[保存 Ctrl+S] ─▶ MainViewModel.SaveAsync
     保存先フォルダの確認（未設定・無い → ダイアログで選ばせる）
     Task.Run の中で:
       OutputFileNamer.CreatePath … 元名_yyyyMMdd_HHmmss.jpg（あれば _2…）
       元画像と同じパスなら中止
       ImageCropper.Crop  … 1024×768 を切り出し
       JpegSaver.Save     … 品質 85 でエンコード → SafeFileWriter で書く
```

## 3. サービス（Services）

どれも「インターフェース + 実装」の組で、ViewModel はインターフェースだけを知る（テストで差し替えるため）。

| インターフェース | 実装 | 中で使う共通部品 |
|---|---|---|
| `IImageLoader` | `ImageLoader` | `FormatRegistry.Decode`・`Flatten`・`BitmapSourceConverter.ToBgr24BitmapSource` |
| `IImageResizer` | `ImageResizer` | `Resize`（Lanczos3）。`CalculateSize` は CoverCropper だけの計算なのでここに残してある |
| `IImageCropper` | `ImageCropper` | `Crop`。`Clamp`・`Center` は純粋関数 |
| `IJpegSaver` | `JpegSaver` | JPEG の `IImageEncoder`・`SafeFileWriter` |
| `IOutputFileNamer` | `OutputFileNamer` | `WebDeza.Core.OutputFileNamer`（拡張子 `.jpg` 固定で包む） |
| `ISettingsService` | `SettingsService` | `WebDeza.Core.JsonSettingsService<AppSettings>` |
| `IDialogService` | `DialogService` | `MessageBox`・`OpenFileDialog`・`OpenFolderDialog`（.NET 8 以降の WPF） |

そのほか:

- `AppPaths`・`AppLog` — `WebDeza.Core` の同名クラスに、アプリ名 `"CoverCropper"` を渡して包んだ static クラス。
- `DefaultFormats` — WIC の形式を登録した `FormatRegistry` を 1 つだけ作って共有する（引数なしの `ImageLoader`・`JpegSaver` が使う）。

### 共通エンジンへの「載せ替え」の跡

CoverCropper は先に単独で作られ、後から画像処理を共通エンジンへ置き換えた（webDeza 設計書 5.5）。そのため:

- サービスは今も WPF の `BitmapSource`（Bgr24）でやり取りし、中で `BitmapSourceConverter` を使ってエンジンの `ImageBuffer` と行き来している。
- `ImageLoader.ApplyOrientation`（static）は、以前のテストのために残っている互換用のメソッド（中身はエンジンの `Orientation.ApplyExif`）。
- 置き換えの前後で出力が変わらないことを、`CoverCropper.Tests` の `BaselineRegressionTests` が基準ファイルと比べて確かめている。

## 4. MainViewModel

CommunityToolkit.Mvvm のソースジェネレーターを使う。

```csharp
public sealed partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage), nameof(StatusText), nameof(WindowTitle))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(ResetPositionCommand))]
    public partial CropState? Current { get; private set; }   // C# 13 の partial プロパティ

    [RelayCommand(CanExecute = nameof(CanEditImage))]
    private async Task SaveAsync() { ... }                    // → SaveCommand が生成される
}
```

- **partial プロパティ + `[ObservableProperty]`** で通知つきプロパティを作る（フィールドに付ける古い書き方ではない）。
- `[NotifyPropertyChangedFor]` で、派生プロパティ（`StatusText` など）の通知を連動させる。
- `[NotifyCanExecuteChangedFor]` で、コマンドの有効・無効を連動させる。
- `IsBusy` の間はコマンドを無効にし、二重実行を防ぐ。`MainWindow` は `IsBusy` を見てマウスカーソルを砂時計にする。
- 重い処理は `await Task.Run(...)` で行い、結果の反映は UI スレッドで行う。
- 例外は種類で分けてメッセージを変える（`NotSupportedException` → M01、`OutOfMemoryException` → 「メモリが不足しています」、それ以外 → M02）。どれもログに書く。
- 設定の保存に失敗しても止めず、ステータスバーに出すだけ（`SaveSettingsQuietly`）。

## 5. View

### MainWindow

- コンストラクターで ViewModel を受け取り、`DataContext` に入れる（コードビハインドで受け取る形）。
- ドラッグ＆ドロップは `PreviewDragOver` / `PreviewDrop` で受け、受け入れの判定（`CanAcceptDrop`）と処理（`DropAsync`）は ViewModel に任せる。
- 矢印キーは `PreviewKeyDown` で受け、`_vm.Move(dx, dy)` を呼ぶ（Shift で 10 px）。Ctrl+O / Ctrl+S は XAML の `KeyBinding`。
- ウィンドウ位置: 閉じるときに `RestoreBounds` を保存し、起動時に仮想画面の内側にあるときだけ復元する（モニター構成が変わったときに画面外に出ないように）。

### CropCanvas（自作コントロール）

`FrameworkElement` を継承し、`OnRender` で直接描く。

- 依存関係プロパティ `Source`・`CropX`・`CropY`（`CropX/Y` は既定で TwoWay バインド）。
- 画像は収まるように縮小表示（拡大はしない）。枠の位置は画像のピクセル座標の整数で持ち、描くときだけ表示倍率を掛ける。
- 枠の外を `GeometryGroup`（`FillRule.EvenOdd`）で暗くし、三分割のガイド線と二重の枠線を描く。
- ドラッグ中は `CaptureMouse`。値は `SetCurrentValue` で変える（バインドを壊さないため）。
- `Brush`・`Pen` は `Freeze` して static に持つ（描画を速くする WPF の定番）。

## 6. 起動処理（App.xaml.cs）

- 例外ハンドラーを 3 つ登録する: `DispatcherUnhandledException`（メッセージを出して続行）、`AppDomain.UnhandledException`・`TaskScheduler.UnobservedTaskException`（ログに書く）。
- DI コンテナーは使わず、`new MainViewModel(new ImageLoader(), ...)` と手で組み立てる。
- コマンドライン引数（エクスプローラーの「送る」やアイコンへのドロップ）があれば、`DropAsync` に渡す。

## 7. 変更するときの注意

- 出力の大きさ・品質は `AppConstants` だけを変える。
- 画像処理の結果が変わる変更（リサイズの計算など）をすると、`BaselineRegressionTests` が失敗する。意図した変更でも、基準ファイルは作り直さない約束（`CoverCropper.Tests/Baseline/README.md`）なので、テストの扱いを先に決める。
- UI の変更は `WebDeza.UiTests` の `R02CoverCropperTests` にも影響する（`Infrastructure/CoverCropperApp.cs` が、コントロールの種類と表示名でボタンやステータスバーを探している）。
