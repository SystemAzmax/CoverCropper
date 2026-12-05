# WebDeza.Tests（webDeza と WebDeza.Core の単体テスト）のコード説明

webDeza 本体（ViewModel・サービス・View の計算）と、アプリ共通の部品（WebDeza.Core）の単体テスト。画面は出さず、ViewModel を直接操作して確かめる。

| 項目 | 内容 |
|---|---|
| 種類 | xUnit のテスト（`net10.0-windows`・`UseWPF`） |
| 参照 | WebDeza（WebDeza.Core などは推移的に参照される） |
| 実行 | `dotnet test WebDeza.Tests` |
| 関連する設計書 | webDeza 設計書 6.2 |

## 1. フォルダ

| フォルダ | 対象 | 主なファイル |
|---|---|---|
| `Core/` | WebDeza.Core | `AppLogTests`・`AppPathsTests`・`FileSizeFormatterTests`・`JsonSettingsServiceTests`・`OutputFileNamerTests` |
| `Services/` | webDeza のサービス | `ExportServiceTests`・`ExportPreviewServiceTests`・`BatchExporterTests`・`FileCollectorTests`・`SettingsServiceTests`・`SettingsPresetTests`（プリセット）・`SettingsTransferTests`（設定の書き出し・読み込み）・`ParameterValuesJsonConverterTests`・`OpenFileFilterTests`・`AppAboutInfoTests`・`AppDisplayNameTests`・`AppInfoProviderTests`（この 3 つは StoreReleaseKit のひな形のまま）・`ThirdPartyNoticesTests`（ライセンス表示のファイルと csproj のパッケージ）・`DisplayLanguageTests`（表示の言語の決め方。`Apply` を確かめるクラスは、プロセス全体の言語を変えるので並列にしない）・`DisplayThemeTests`（画面のテーマの決め方と `ThemeMode` への対応。`Application` は作らない） |
| `Resources/` | 画面の文字列 | `XamlStringsTests`（XAML が参照するキーが resx にあるか・XAML に日本語が残っていないか・言語ごとにメニューのアクセスキーが重ならないか）・`EnglishTextTests`（値を入れる英語の文。そのスレッドだけ表示言語を英語にする）・`StringsResourceTests`（英語と日本語の resx のキーと `{0}` の番号がそろっているか、各言語の値が出るか） |
| `ViewModels/` | ViewModel | `MainViewModel*Tests`（開く・コマンド・画像の一覧・比率・保存・一括保存・すぐかけるフィルター・設定の管理・設定の書き出しと読み込みに分割）・`ZoomSliderTests`・`ZoomPercentParserTests`（倍率のスライダーと入力欄）・`SettingsCategoryDialogViewModelTests`・`NameInputDialogViewModelTests`・`DocumentViewModelTests`・`FilterPanelViewModelTests`・`ExportDialog*Tests`（保存のプリセットは `ExportDialogPresetTests`）・`FilterPanelPresetTests`（フィルターのプリセット）・`ParameterViewModelTests` など |
| `Views/` | View の計算（純粋関数） | `ViewTransformTests`・`WindowLayoutTests`・`SelectToolTests`・`ToolTests`・`EditorCanvasTests`・`EditorCanvasZoomTests`（指定の倍率へのズーム）・`FilterMenuLayoutTests`・`PreviewViewportTests`・`WindowPlacementTests`・`MainWindowXamlTests`（MainWindow.xaml と App.xaml を XML として読み、UI テストが頼る名前やスタイルの決まりを確かめる。リソースの参照は `Ja` で日本語の値に読み替える）・`DocumentWindowXamlTests`（子ウィンドウの角丸と影のスタイルと、影の板の置き場所を、App.xaml と DocumentWindow.xaml を XML として読んで確かめる） |
| 直下 | 登録と拡張 | `AppModulesTests`（標準の登録）・`ExtensionTests`（足すだけで画面に出ること） |
| 直下 | 補助 | `Fakes.cs`・`TestSupport.cs`・`TestCulture.cs` |

`MainViewModel` のテストは大きいので、機能ごとにファイルを分けている（`MainViewModelCommandTests` だけで約 50 件）。

## 2. 補助クラス

| クラス | 内容 |
|---|---|
| `FakeFormat`（`IImageFormat` + `IImageDecoder`） | 読み込みの結果や投げる例外を決めておける。読み込みの最初に呼ぶ処理（`OnDecode`）を差し込んで、「読み込み中」の状態を確かめられる |
| `FakeDialogs`（`IDialogService`） | 出したエラー・確認の文を記録し、「開く」で返すパス・確認への答え・ダイアログで行うことを決めておける |
| `FakeFilter`（`IImageFilter`） | パラメーター「量」だけのフィルター。呼ばれたときの状況（PixelScale など）を記録する |
| `TempFolder` | テストごとの一時フォルダ |
| `TestCulture` | `ModuleInitializer` で、テストの表示言語を `ja-JP` に固定する（日本語の文字列で判定するため。英語の Windows や CI でも同じ結果になる） |
| `ManualTimeProvider` | 時刻を手で決める `TimeProvider`（UTC 固定。ファイル名の日時のテスト用） |

## 3. テストの書き方

### ViewModel のテスト

```csharp
var dialogs = new FakeDialogs { /* 「開く」で返すパスなど */ };
var vm = new MainViewModel(formats, new SettingsService(formats, temp.Combine("settings.json")), dialogs, log, tools, filters);
await vm.OpenPathsAsync([path]);
await vm.CropCommand.ExecuteAsync(null);
Assert.Equal(800, vm.ActiveDocument!.ImageWidth);
Assert.Equal(["…"], dialogs.Errors);
```

- `MainViewModel` のコンストラクターは、テストのために道具・フィルター・保存の処理を省略・差し替えられるようにしてある（引数が null なら無し・既定）。
- 設定ファイルは一時フォルダのパスを渡す（本物の `%APPDATA%` を触らない）。
- ダイアログは `FakeDialogs` にして、出したメッセージを文で確かめる。
- 非同期のコマンドは `ExecuteAsync` で待つ。

### View のテスト

キャンバスやワークスペースの「計算」は static の純粋関数に切り出してあるので（`ViewTransform`・`WindowLayout`・`SelectTool.HitHandle`・`EditorCanvas.ImageRectToView` など）、画面を作らずにテストする。WPF の部品を作る必要があるテスト（`ToolTests` の一部と `EditorCanvasZoomTests`。キャンバスは画面に出さず、`Measure`・`Arrange` で大きさだけ決める）だけ、STA のスレッドを自分で作って実行する。

### 拡張のテスト（ExtensionTests）

標準の登録（`AppModules.Register`）の後に、テスト用の形式・フィルター・道具を 1 行ずつ足すだけで、「開く」の種類・保存の形式の一覧とオプションの入力欄・フィルターの一覧・道具のボタンに現れ、使えることを確かめる。**「登録で増やせる」という設計を、テストで守っている**例。
