# WebDeza（webDeza 本体）のコード説明

Web 用の画像を編集する WPF アプリ。複数の画像を子ウィンドウで並べ、選択範囲・切り抜き・回転・フィルターで編集し、ファイルサイズと画質を確かめながら保存する。画像処理はすべて共通エンジン（WebDeza.Imaging）で行い、このプロジェクトは画面・状態・操作の流れを受け持つ。

| 項目 | 内容 |
|---|---|
| 種類 | WPF アプリ（`WinExe`・`net10.0-windows`・x64）。プロジェクト名・名前空間は `WebDeza`、製品名・exe 名は `webDeza` |
| 参照 | WebDeza.Imaging・WebDeza.Imaging.Wic・WebDeza.Core・WebDeza.Modules、NuGet: CommunityToolkit.Mvvm |
| 見た目 | WPF 組み込みの Fluent テーマ。明暗は設定のテーマ（既定はダーク。`App.xaml` には既定の `ThemeMode="Dark"` を書き、起動したときに `DisplayTheme.Apply` で設定のテーマへ切り替える） |
| 設定・ログ | `%APPDATA%\webDeza\settings.json`・`logs\app.log` |
| 関連する設計書 | `WebDeza/doc/webDeza_設計書.md`（特に 4 章の画面、5.6 の構成、5.7 の座標系、5.8 の処理の順序、5.10 の注意点） |

設計書 5.6 にクラスの役割の表があるので、この文書は「コードを読む順番」と「処理の流れ」と「足し方」に重点を置く。

## 1. フォルダとファイル

| パス | 内容 |
|---|---|
| `App.xaml(.cs)` | 起動。例外ハンドラー、登録、ViewModel とウィンドウの組み立て。`App.xaml` に色・スタイルのリソースをまとめてある |
| `Assets/AppIcon.ico` | アイコン（`tools/IconGenerator` の `--app webdeza` で作る。`doc/BuildGuide.md`） |
| `AppInfo.cs` | 製品名 `"webDeza"`（データフォルダ名などの識別子に使う。画面に出すアプリ名は `Services/AppInfoProvider`） |
| `Messages.cs` | 画面に出すメッセージ（設計書 4.7 の M01〜M33）の入口。文はリソース（キーは `M01_…` のように ID から）から出し、値は `Messages.Format`（`CurrentCulture`）で入れる |
| `Resources/Strings.resx`・`Strings.ja.resx` | 画面の文字列（英語が既定の言語、日本語はサテライト `ja\webDeza.resources.dll`。設計書 F-16）。ビルドのときに obj に型付きのクラス `WebDeza.Resources.Strings` ができる |
| `ThirdPartyNotices.txt` | ［ヘルプ］→［ライセンス情報］で開くライセンス表示。手で直さず、`tools/notices/build-notices.sh` で作る（`doc/BuildGuide.md`） |
| `Composition/AppModules.cs` | 登録の入口。形式・フィルターは `ImagingModules` に任せ、道具（選択・手のひら）をここで登録 |
| `Models/AppSettings.cs` | 設定ファイルの形（`ExportSettingsData`・`SelectionAspectData`・`ColorText` も）。保存とフィルターのプリセット（`ExportPresetData`・`FilterPresetData`）と、名前と数の決まり（`PresetName`）も |
| `Models/SettingsCategory.cs` | 設定の項目のまとまり（既定値に戻すとき・読み込むときに選ぶ。設計書 F-17）と、その並び・名前・説明、書き出し・読み込みで扱うまとまり（`SettingsCategories.Transferable`） |
| `Models/SettingsExportFile.cs` | 設定の書き出しのファイルの形（先頭に `Format` と `Version`。ウィンドウと言語は入れない） |
| `Services/` | 保存・一括保存・プレビュー計算・ファイル収集・設定・ダイアログ・アプリの情報 |
| `ViewModels/` | 画面の状態とコマンド |
| `Views/MainWindow.xaml(.cs)` | メインウィンドウ（メニュー・ツールバー・ワークスペース・編集パネル・ステータスバー） |
| `Views/Workspace/` | 自前の MDI（子ウィンドウ）: `DocumentWorkspace`・`DocumentWindow`・`WindowLayout` |
| `Views/Canvas/` | キャンバスと道具: `EditorCanvas`・`ViewTransform`・`ICanvasTool` など・`SelectTool`・`HandTool`・`ToolRegistry` |
| `Views/Parameters/` | パラメーターの入力欄の自動生成（`ParameterTemplates.xaml`）、Windows の色の設定ダイアログ |
| `Views/Dialogs/` | 保存のダイアログ（`ExportDialog`・`ExportPreviewCanvas`）、画像サイズのダイアログ、設定の項目のまとまりを選ぶダイアログ（`SettingsCategoryDialog`）、名前を入れるダイアログ（`NameInputDialog`） |
| `Views/`（直下） | `KeyRouting`（キーの振り分け）・`FilterMenuLayout`（メニューの並び）・`NumberInput`・`WindowPlacement`・`MonitorWorkArea`（今のモニターの作業領域） |

## 2. 全体の構造

```
MainWindow ──DataContext──▶ MainViewModel
 ├ メニュー・ツールバー ─────▶ 各 Command（アクティブな画像に取り次ぐ）
 ├ 編集パネル ──────────────▶ SelectionPanel（SelectionPanelViewModel）
 │                            FilterPanel（FilterPanelViewModel → ParameterViewModel[]）
 ├ DocumentWorkspace ───────▶ Documents（ObservableCollection<DocumentViewModel>）
 │   └ DocumentWindow × n ──▶ DocumentViewModel（画像 1 枚）
 │       └ EditorCanvas ────▶ IEditorSession（= DocumentViewModel）＋ 今の道具（ICanvasTool）
 └ ステータスバー ──────────▶ StatusText（左の文字）
                              ZoomText・ZoomSliderPosition（右端の倍率の入力欄とスライダー）

保存のダイアログ（ExportDialog）──▶ ExportDialogViewModel ──▶ ExportPreviewService / ExportService / BatchExporter
```

- **`MainViewModel`** はアプリ全体（開いている画像の一覧、アクティブな画像、メニューのコマンド、道具、選択範囲の比率、ステータスバー）。
- **`DocumentViewModel`** は画像 1 枚（今の画像・履歴・選択範囲・表示用画像・子ウィンドウの位置）。キャンバスと道具の窓口 `IEditorSession` を実装する。
- **ズームの状態は ViewModel に持たせない**（表示だけの関心事なので `EditorCanvas` が持つ）。ViewModel から View への依頼（ズーム・並べ方・終了）は、ViewModel のイベント（`ZoomRequested`・`ArrangeWindowsRequested`・`ExitRequested`）を `MainWindow` が受けて伝える。倍率は、キャンバスが `DocumentViewModel` の `ZoomPercent`・`MinZoomPercent`・`MaxZoomPercent` に書いた値を、`MainViewModel` がステータスバーの入力欄とスライダーに出す。［表示サイズ…］は `ZoomInputFocusRequested` で、`MainWindow` が入力欄にフォーカスを移す。
- DI コンテナーは使わず、`App.OnStartup` で手で組み立てる。

## 3. 起動（App.xaml.cs）

1. ログ（`AppLog`）を作り、未処理例外のハンドラーを 3 つ登録（CoverCropper と同じ形）
2. 表示の言語を決める（`SettingsService.LoadLanguage` で設定から言語だけを読み、`DisplayLanguage.Resolve`。無ければ Windows の表示言語）。`DisplayLanguage.Apply` で `CurrentUICulture` に入れ、ログに書く。**形式とフィルターの登録より前に**決める（フィルターと形式のオプションの名前は、作ったときの表示言語で決まるため。設計書 F-16）
3. `FormatRegistry`・`FilterRegistry`・`ToolRegistry` を作り、`AppModules.Register` で登録
4. 設定は**形式の登録の後に**読んで検証する（形式 Id とオプションの検証に使うため。言語と合わせて 2 回読む）
5. `new MainViewModel(formats, settingsService, new DialogService(), log, tools, filters)`
6. 画面のテーマを当てる（`DisplayTheme.Apply(this, viewModel.SelectedTheme)`。設定に無ければダーク）。ログに書き、`ThemeChangeRequested` を受けてその場で切り替えるようにする（設計書 F-12）。**ウィンドウを作る前に**当てる
7. `new MainWindow(viewModel).Show()`、コマンドライン引数があれば `OpenPathsAsync`

## 4. ViewModel

### 4.1 CommunityToolkit.Mvvm の使い方

webDeza はフィールドに `[ObservableProperty]` を付ける書き方（CoverCropper は partial プロパティの書き方。どちらも同じパッケージで使える）。

```csharp
[ObservableProperty]
[NotifyPropertyChangedFor(nameof(HasImage), nameof(WindowTitle), nameof(StatusText))]
[NotifyCanExecuteChangedFor(nameof(CloseCommand), nameof(CropCommand) /* … */)]
private DocumentViewModel? _activeDocument;        // → ActiveDocument プロパティが生成される

partial void OnActiveDocumentChanged(DocumentViewModel? oldValue, DocumentViewModel? newValue) { … }

[RelayCommand(CanExecute = nameof(CanCrop))]
private Task CropAsync() { … }                     // → CropCommand（非同期）が生成される
```

- `IsBusy`（読み込み中・どれかの画像が編集の確定中）が変わると、ほとんどのコマンドの有効・無効が変わる。`[NotifyCanExecuteChangedFor]` にまとめて並べてある。
- `CanExecute` の条件はコマンドの中でももう一度確かめる（ショートカットから呼ばれたときのため）。

### 4.2 MainViewModel の区画

`MainViewModel.cs` は `// ---- 区画名` のコメントで区切ってある。主な区画:

| 区画 | 主なメンバー |
|---|---|
| 開く | `OpenCommand`・`OpenPathsAsync(paths)`（D&D・引数もここ）・`LoadDocumentAsync` |
| 切り替え・並べ方・ズーム | `NextDocumentCommand`・`CascadeWindowsCommand`・`ZoomInCommand`・`ZoomToPercentCommand` など（View へのイベントを出すだけ）。ステータスバーの倍率の操作は `ZoomText`（入力欄）・`ZoomSliderPosition`・`ZoomSliderTicks`・`IsZoomEnabled`・`ShowZoomInputCommand`（［表示サイズ…］） |
| 道具 | `ToolItems`・`CurrentTool`・`SelectToolByShortcut(key)` |
| 選択範囲 | `SelectAllCommand`・`DeselectCommand` |
| 元に戻す・やり直し | `UndoCommand`・`RedoCommand`・`UndoHeader`（「元に戻す: ぼかし」） |
| 画像の編集 | `CropCommand`・`RotateRightCommand`・`FlipHorizontalCommand`・`ResizeImageCommand` |
| フィルター | `SelectFilterCommand`（パラメーターあり → 編集パネルで選ぶ）・`ApplyFilterCommand`（パラメーターなし → すぐかける） |
| 選択範囲の比率 | `AspectOptions`・`SelectedAspect`・`SwapAspectCommand` |
| 保存 | `ExportCommand`・`ExportAllCommand`（保存のダイアログを開く） |
| 閉じる・終了 | `CloseCommand`・`CloseAllCommand`・`ExitCommand`・`ConfirmExit()` |
| 表示の言語 | `RunningLanguage`（今の画面の言語）・`SelectedLanguage`（次の起動で使う言語。メニューのチェック）・`SelectLanguageCommand`（設定に保存して M32） |
| 画面のテーマ | `SelectedTheme`（今のテーマ。メニューのチェック）・`SelectThemeCommand`（`ThemeChangeRequested` で App に切り替えを頼み、設定に保存する。メッセージは出さない） |
| 設定の管理 | `ResetSettingsCommand`（まとまりを選んで既定値に戻し、画面に反映して M33）・`WindowPlacementResetRequested`（メインウィンドウを既定の位置と大きさにするよう View に頼むイベント） |

### 4.3 画像を開く流れ

```
OpenPathsAsync(paths)
  ├ Task.Run: FileCollector.Collect … フォルダの展開・対応拡張子・重複・既に開いている・自然順・50 枚の上限
  ├ 1 枚ずつ LoadDocumentAsync
  │    Task.Run: FormatRegistry.Decode → DisplayImage.Create（長辺 4096 px に縮小した表示用画像）
  │    → new DocumentViewModel(...)。失敗は例外の種類でメッセージを変える（M01・M21・M02）
  ├ Documents.Add（DocumentWorkspace が子ウィンドウを作る）
  └ 最後のものをアクティブに。結果をステータスバー（M09・M14・M15）かダイアログ（M29）に出す
```

### 4.4 編集の確定（いちばん大事な流れ）

**画像を変える編集は、すべて `DocumentViewModel.ApplyEditAsync` を通る。**

```csharp
public Task ApplyEditAsync(string name,
    Func<ImageBuffer, CancellationToken, ImageBuffer> edit,  // 今の画像 → 新しい画像（バックグラウンドで呼ぶ）
    PixelRect? changedRegion,   // 一部だけ変わるときの範囲（履歴が範囲だけを持つ）
    PixelRect? newSelection,    // 編集の後の選択範囲
    bool resetView);            // 全体表示に戻すか（大きさが変わる編集）
```

1. `IsBusy = true`（`MainViewModel` がこれを見て、アプリ全体を確定中にする）
2. `Task.Run` の中で `edit(image)` と `DisplayImage.Create(edited)`（表示用画像もバックグラウンドで作る）
3. UI スレッドで `History.Push(name, next, changedRegion)`
4. 選択範囲・`ResetViewRequest`・表示用画像を更新し、変更を通知
5. 失敗（例外・メモリ不足）したら、画像も履歴も変えずにログに書き、M28 を出す（フィルターのバグでアプリを落とさない）

呼び出し例（`MainViewModel`）:

| 操作 | edit | changedRegion | newSelection | resetView |
|---|---|---|---|---|
| 切り抜き | `Crop.Apply(image, selection)` | null | null | true |
| 回転 | `Orientation.Apply(image, orientation)` | null | null | true |
| 反転 | `Orientation.Apply(...)` | null | 反転した位置 | false |
| 画像サイズ | `Resize.Apply(image, w, h)` | null | null | true |
| フィルター | `RegionFilter.Apply(image, selection, filter, values, ForExport)` | selection | selection | false |

元に戻す・やり直し（`UndoAsync`・`RedoAsync`）も、表示用画像を作り直すので同じく確定中になる。表示用画像を作れなかったときは、履歴を逆に 1 段動かして元に戻す。

### 4.5 表示用画像（DisplayImage）とプレビュー

- 大きな画像をそのまま描くと重いので、キャンバスには長辺 4096 px 以下に縮小した**表示用画像**を描く（`DisplayImage`）。`ImageWidth`/`ImageHeight` はフル解像度の大きさで、キャンバスはその大きさとして描く。
- フィルターのプレビューは、表示用画像にフィルターをかけたもの。選択範囲は `ToDisplayRect` で表示用画像の座標に換算し、`FilterContext(PixelScale)` で半径などを換算する（確定後と見た目をそろえる）。
- `DocumentViewModel` は `BaseDisplay`（今の画像の表示用画像）と `Display`（プレビュー中はプレビュー）を持つ。`SetPreview(preview)` でプレビューを出し、`null` で戻す。**プレビューは画像も履歴も変えない。**

### 4.6 FilterPanelViewModel（編集パネルの「フィルター」）

- 一覧はパラメーターのあるフィルターだけ（無いものはメニューからすぐかける）。
- フィルターを選ぶと `ParameterViewModel.CreateAll(filter.Parameters)` で入力欄を作り、値の変化（`ValueChanged`）でプレビューを頼む。
- プレビューの計算（`RunPreviewsAsync`）は 1 つずつバックグラウンドで行い、計算中に値が変わったら、前の計算の開始から 50 ms 以上空けて最後の値でやり直す（スライダーの操作中は間引かれ、止まったら必ず最後の値になる）。
- 古い結果を捨てる判定に `_previewEpoch`（世代番号）と `ReferenceEquals(document.BaseDisplay, baseDisplay)` を使う。**非同期の結果を反映する前に「まだ同じ状況か」を確かめる**、という書き方の参考になる。
- ［適用］はフル解像度の画像に `RegionFilter.Apply` をかけて `ApplyEditAsync`。
- レンガ模様のように既定値で画像が変わるフィルターは、適用した直後などに「休む」（`IsResting`）。二重にかかったように見えるのを防ぐため（設計書 F-06）。
- フィルターのプリセット（設計書 F-17）は、設定の `FilterPresets` を `() => Settings.FilterPresets` で受け取り、使うたびに取る（既定値に戻すとリストが新しくなるため。戻した後は `MainViewModel` が `RefreshPresets` を呼ぶ）。選択欄は今のフィルターのものだけ。値を既定値に戻す処理（`ResetValues`）と値の変化で、選択欄を空にする。

### 4.7 ParameterViewModel（入力欄の自動生成）

- 抽象クラス `ParameterViewModel` と、種類ごとの派生 `NumericParameterViewModel`・`BooleanParameterViewModel`・`ChoiceParameterViewModel`・`ColorParameterViewModel`。`Create(descriptor)` が種類で派生を選ぶ。
- 値はいつも `ParameterDescriptor.Coerce` した形で持つ。入力は範囲に丸め、読めなければ受け付けずに今の値を出し直す。
- 画面は `Views/Parameters/ParameterTemplates.xaml` の、**派生の型ごとの `DataTemplate`（`DataType="{x:Type vm:...}"`）**で作られる。`App.xaml` でマージしてあるので、`ContentControl`/`ItemsControl` に ViewModel を置くだけで入力欄になる。
- フィルターのパラメーターと、保存のダイアログの形式のオプションの両方で使う。

### 4.8 ほかの ViewModel

| クラス | 役割 |
|---|---|
| `SelectionPanelViewModel` | 選択範囲の X・Y・幅・高さの入力欄。Enter かフォーカスが外れたときに当てはめる |
| `AspectOptionViewModel` | 比率の選択欄の項目（自由 / 元画像と同じ / 1:1・4:3・3:2・16:9 / カスタム） |
| `ExportDialogViewModel` | 保存のダイアログ（977 行と大きい）。形式・オプション・品質の決め方と上限・背景色・出力先・保存サイズ・プレビュー・保存と一括保存・保存のプリセット（設定の `ExportPresets` をそのまま受け取って書き換え、書き換えたら `MainViewModel` に設定を保存してもらう） |
| `ImageSizeDialogViewModel` | 画像サイズのダイアログ（縦横比を保つ） |
| `SettingsCategoryDialogViewModel` | 設定の項目のまとまりを選ぶダイアログ（チェックボックス。1 つも選ばないと押せない）。タイトル・説明・ボタンの文字を変えて、既定値に戻す（`ForReset`。最初はすべてオフ）と読み込み（`ForImport`。ファイルにあるまとまりだけで、最初はすべてオン）で使う |
| `NameInputDialogViewModel` | 名前を入れるダイアログ（プリセットの名前。`PresetName` の規則に合わないと［OK］が無効で、理由を出す） |
| `ToolItemViewModel` | 道具のボタン 1 つ |
| `WindowArrangement`・`ZoomAction` | View へのイベントで渡す列挙型。ズームは `ZoomRequest`（`ZoomAction` と、`ToPercent` のときの倍率）で渡す |
| `ZoomSlider`・`ZoomPercentParser` | ステータスバーの倍率のスライダーの換算（対数の目盛り。位置は 0〜1）と、倍率の入力欄の読み取り（全角も読み、範囲に収める）。画面を使わずにテストできる static クラス |

## 5. 保存（Services）

```
ExportDialogViewModel
  ├ 設定を変えるたびに（200 ms 間引き）ExportPreviewService.RequestAsync(image, settings)
  │     Task.Run: ExportRenderer.Render → ExportEncoder.Encode → 同じ形式で Decode（圧縮後の見た目）
  │     「保存する画像」は条件が同じなら作り直さない（品質を変えただけならエンコードだけやり直す）
  │     新しい依頼が来たら前の計算を取り消す
  │     → ExportPreviewResult（バイト列・圧縮前・圧縮後・元にした画像と設定）
  ├ ［保存］ExportService.Export(image, sourcePath, folder, settings, ct, precomputed)
  │     precomputed.Matches(image, settings) なら、そのバイト列をそのまま書く（表示したサイズ = ファイルのサイズ）
  │     そうでなければその場でエンコード。OutputFileNamer → SafeFileWriter（元画像のパスは守る）
  └ ［すべて保存］BatchExporter … 1 件ずつ同じ流れ。IProgress<BatchProgress> で進捗、1 件ごとに取り消しを確かめる
```

- `ExportPreviewResult.Matches` は「画像は参照で、設定は中身で」比べる（`ImageBuffer` が不変なので、参照が同じなら中身も同じ）。
- 保存できたら `DocumentViewModel.MarkExported(stateId)` でタイトルの「*」を消す。
- 出力先と設定は、保存できたときだけ設定ファイルに記録する（［キャンセル］では記録しない）。
- 保存のプリセットは例外で、ダイアログで保存・削除したときにすぐ書く。プリセットを選んで値を入れている間（`_applyingPreset`）は、値の変更で選択欄を空にしない。

### そのほかのサービス

| クラス | 内容 |
|---|---|
| `FileCollector` | 開くパスの整理（フォルダは直下だけ・自然順・重複除去・上限） |
| `NaturalStringComparer` | エクスプローラーと同じ自然順（`img2` < `img10`） |
| `SettingsService` | `JsonSettingsService<AppSettings>` に `ParameterValuesJsonConverter` を渡して読み書きし、**読んだ値を検証する**（壊れていれば M20、未登録の形式は JPEG にして M25）。`Reset` は、選んだまとまりの項目だけを既定値にする（表示の言語は戻さない）。プリセットは `ValidateExportPresets`・`ValidateFilterPresets` で確かめる（フィルターのプリセットのために `FilterRegistry` も受け取る）。設定の書き出しは `ExportTo`、読み込みは `ImportFrom`（読めなければ `SettingsImportException`）で読んで検証し、`Import` で選んだまとまりだけを入れる（プリセットは足す） |
| `DisplayLanguage` | 表示の言語（`ja`・`en`）を決める（`Resolve`）・設定の値を確かめる（`Normalize`）・`CurrentUICulture` に入れる（`Apply`）。設計書 F-16 |
| `DisplayTheme` | 画面のテーマ（`dark`・`light`・`system`）を決める（`Resolve`。無し・知らない値はダーク）・設定の値を確かめる（`Normalize`）・`ThemeMode` にする（`ToThemeMode`）・`Application.ThemeMode` に入れる（`Apply`）。試験的な API の警告 WPF0001 は、ここだけで抑える。設計書 F-12 |
| `ParameterValuesJsonConverter` | `ParameterValues` ⇔ `{ "quality": 85 }` の JSON。小数部の無い数値は long、ある数値は double |
| `DialogService`（`IDialogService`） | エラー・確認・タイトルを指定したメッセージ（`ShowMessage`）・ファイルとフォルダの選択・保存と画像サイズと設定の項目と名前の入力のダイアログ・既定のアプリで開く（`OpenWithDefaultApp`）。テストでは偽物に差し替える |
| `AppAboutInfo`・`AppDisplayName`・`AppInfoProvider` | メニュー［ヘルプ］の「アプリの情報」（設計書 F-15）。StoreReleaseKit のひな形をコピーしたもので、キットと見比べやすいように、名前の付け方（`USER_GUIDE_BASE_URL` など）・コメント・テストのメソッド名（日本語）はひな形のまま。`AppInfoProvider.GetProductName()` が、ウィンドウとメッセージのタイトルに出すアプリ名（表示言語に合わせる）。バージョンは csproj の `<Version>`、著作権表記は `<Copyright>` から取る。使い方ガイドの URL（`USER_GUIDE_BASE_URL`）は、このリポジトリではなく公開リポジトリ `SystemAzmax/webDeza` の `docs`（このリポジトリは完成後にプライベートにするため） |

## 6. View

### 6.1 MainWindow

- コードビハインドは「ViewModel で表せないこと」だけ: D&D、キーの振り分け、ViewModel のイベントを受けてワークスペース・キャンバスに伝える、メニュー［フィルター］と［ウィンドウ］の項目を作る、ウィンドウ位置の保存と復元（設定を既定値に戻したときは、`WindowPlacement.GetDefaultBounds` で今のモニターの中央に置き直す）。
- **キーの振り分け（`KeyRouting`）**: `PreviewKeyDown` で、修飾キーなし（または Shift だけ）のキーを、まずアクティブな画像の道具に渡し（矢印で選択範囲を動かすなど）、使われなければ道具の切り替え（M / H）にする。入力欄・スライダー・コンボボックス・メニューにフォーカスがあるときは渡さない。Ctrl・Alt つきは XAML の `InputBindings` に任せる。
- **メニュー［フィルター］（`FilterMenuLayout`）**: XAML に、利用者が決めた順に**無効の項目**を `Tag="フィルターの Id"` で並べておき、起動時に登録されたフィルターと Id が合う項目を本物の項目に置き換える。どこにも無いフィルターは先頭に登録順で入る。パラメーターのあるものは「…」付きで `SelectFilterCommand`、無いものは `ApplyFilterCommand` につなぐ。
- **専用の入力欄**: フィルターの Id をキーにした `DataTemplate` をリソースに足すと、自動生成の入力欄の代わりにそれが使われる（`UpdateFilterInputsTemplate`）。

### 6.2 ワークスペース（自前の MDI）

WPF には MDI が無いので自作している。

- `DocumentWorkspace`（`Panel` の派生）: `Documents` の 1 件ごとに `DocumentWindow` を作り、`DocumentViewModel.WindowBounds` の位置に置く。手前・奥、最大化（全体で 1 つの状態）、ワークスペースの大きさが変わったときの寄せ直し。
- `DocumentWindow`（`UserControl`）: タイトルバーと `EditorCanvas`。ドラッグで移動・縁で大きさ変更。角を丸め（中身は `Clip` で切り抜く）、枠の後ろの中身の無い板に影（`DropShadowEffect`）を掛ける。影はアクティブかどうかでスタイルを替え、最大化している間は角を四角にして隠す。
- `WindowLayout`（static・純粋関数）: 新しく開く位置、重ねて表示、並べて表示、内側へ寄せる、移動とリサイズの計算。**画面を使わずにテストできるよう、計算を純粋関数に切り出す**のがこのリポジトリの定番。

### 6.3 キャンバスと道具

| 型 | 役割 |
|---|---|
| `EditorCanvas`（`FrameworkElement`、`ICanvasHost`） | 市松模様・表示用画像・選択範囲の縁を `OnRender` で描く。ホイールのズーム、中ボタン・Space+ドラッグのパンはキャンバスが処理し、それ以外のマウスとキーは今の道具に渡す。描くたびに、今の倍率とズームできる範囲（%）を `ZoomPercent`・`MinZoomPercent`・`MaxZoomPercent` に書き、`DocumentViewModel` に渡す（OneWayToSource）。`ZoomToPercent` で指定の倍率にする |
| `ViewTransform`（record struct） | 表示倍率と位置。`Fit`・`ZoomAt`・`ZoomTo`（倍率を指定）・`ClampPan`・`ImageToView`・`ViewToImage`・`PercentRange`（ズームできる範囲を % で）。100% は「画像 1 px = 画面の 1 物理ピクセル」なので DPI を考える |
| `IEditorSession` | 道具から見た画像（大きさ・選択範囲・規則・変更通知）。`DocumentViewModel` が実装 |
| `ICanvasHost` | 道具から見たキャンバス（今の表示・DPI・描き直し・パン・キャプチャ） |
| `ICanvasToolFactory` / `ICanvasTool` | 道具の種類（Id・名前・キー・ボタンのアイコン（省略できる）。全画像で共通）/ 道具の実体（キャンバスごと） |
| `SelectTool` | 選択範囲を作る・動かす・ハンドルで大きさを変える・矢印で動かす。計算は `CropFrameCalculator` |
| `HandTool` | 左ドラッグでパン（`host.BeginPan` を呼ぶだけ） |

### 6.4 ダイアログ

- `ExportDialog`: 左右に圧縮前・圧縮後を並べる `ExportPreviewCanvas`。左右のズームとパンは `PreviewViewport`（`ViewTransform` を共有）で連動させる。
- `ImageSizeDialog`: 幅・高さ・縦横比を保つ。
- `SettingsCategoryDialog`: 設定の項目のまとまりのチェックボックス（下に、入る項目を薄い文字で出す）。
- `NameInputDialog`: 名前の入力欄と、規則に合わないときの理由。

## 7. 足し方

| 足すもの | すること |
|---|---|
| フィルター | `WebDeza.Imaging/Filters/` に実装 → `WebDeza.Modules/ImagingModules.cs` に登録 → メニューの位置を決めるなら `MainWindow.xaml` の［フィルター］の無効の項目（`Tag`）を合わせる。入力欄は自動。ショートカットは `MainWindow.xaml.cs` の `FilterShortcuts` |
| フィルターの専用の入力欄 | フィルターの Id を `x:Key` にした `DataTemplate` をリソースに足す |
| 形式 | `IImageFormat` を実装して `ImagingModules` に登録。「開く」の種類・D&D・保存の形式・オプションの入力欄は自動 |
| 道具 | `ICanvasToolFactory` と `ICanvasTool` を実装し、`Composition/AppModules.cs` に `tools.Register(...)` を 1 行。ボタンとキーは自動。ボタンのアイコンは `IconGlyph` に Segoe Fluent Icons の文字を返す（省くとキーの文字） |
| 画像を変えるメニューの操作 | `MainViewModel` に `[RelayCommand]` を足し、中で `ApplyEditAsync(document, 名前, (image, token) => ..., ...)` を呼ぶ。`IsBusy` の `[NotifyCanExecuteChangedFor]` にもコマンドを足す |
| メッセージ | 文を `Resources/Strings.resx` と `Strings.ja.resx` に足し（キーは設計書 4.7 の番号から始める）、`Messages.cs` にプロパティか関数を足す |
| 画面の文字列 | `Resources/Strings.resx`（英語）と `Strings.ja.resx`（日本語）の両方に同じキーを足し（`StringsResourceTests` が抜けを見つける）、XAML は `{x:Static res:Strings.キー}`、C# は `Strings.キー` で参照する。英語は設計書 F-16 の用語の対訳に従う |
| 設定の項目 | `Models/AppSettings.cs` にプロパティを足し、`SettingsService.Load` で検証する（古い設定との互換は不要という方針） |

## 8. 注意点

- **UI スレッドとバックグラウンドの分担**: 重い計算（デコード・フィルター・リサイズ・エンコード・表示用画像）は `Task.Run`、`ImageHistory` と ViewModel の状態は UI スレッドだけで触る。`BitmapSource` は `Freeze` 済みのものをバックグラウンドで作って渡す。
- **非同期の結果の捨て方**: プレビュー・保存サイズの計算は、新しい依頼で前を取り消し、結果を反映する前に「同じ画像・同じ条件か」を確かめる。
- **閉じた画像への参照を残さない**（設計書 5.10-11）。イベントの購読を外す（`OnDocumentsChanged`・`CloseAll`）。大きな画像はメモリを多く使うため。
- **Ctrl+Z の扱い**: 入力欄にフォーカスがあるときは、入力欄の文字の元に戻すになる（WPF の標準の動き。設計書 4.4）。
- **XAML の `{x:Static res:Strings.…}`**: WPF は XAML をコンパイルするときに仮のプロジェクト（`*_wpftmp.csproj`）を作り、そこでは obj に作った `Strings` が見えない。そのため csproj で、XAML のコンパイルの前に `Strings` を作り（`GenerateStringsBeforeMarkup`）、仮のプロジェクトにだけコンパイルに足している。
- **設定は書き換えてよい**（開発中）。exe を起動すると本物の `%APPDATA%\webDeza\settings.json` が変わる。
- UI の変更は `WebDeza.UiTests`（FlaUI）にも影響する。UI テストはコントロールを `x:Name`（UI Automation の AutomationId になる）・表示名・コントロールの種類で探しているので、これらを変えたら UI テストも直す。D&D 中のハイライトは、色（`#3A96DD`）の画素を数えて確かめている（T03）ので、ハイライトの色を変えるときと、ワークスペースにこの色のものを足すとき（画像が無いときの案内など）は、`WebDezaApp.DropHighlightPixels` と合わせる。
- **画面の文字はリソースから出す**（設計書 F-16）。XAML に日本語を直接書かない（`XamlStringsTests` が見つける）。UI テストは日本語の画面で、ボタンやメニューを日本語の名前で探すので、日本語の resx の値（ツールバーの `AutomationProperties.Name` など）を変えるときは UI テストも直す。英語を足したら、メニューのアクセスキーが重ならないか（`XamlStringsTests`）を見る。
