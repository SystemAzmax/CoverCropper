# WebDeza.UiTests（webDeza と CoverCropper の UI テスト）のコード説明

ビルドした 2 つのアプリの exe を起動し、FlaUI（UI Automation の UIA3）でマウスとキーボードを実際に動かして画面を操作するテスト。手動テスト手順（`WebDeza/doc/webDeza_手動テスト手順.md`）のうち、自動で判定できるものをテストにしたもの。

| 項目 | 内容 |
|---|---|
| 種類 | xUnit のテスト（`net10.0-windows`・`UseWPF`・`UseWindowsForms`） |
| NuGet | FlaUI.UIA3 |
| 参照 | WebDeza・CoverCropper（**ビルドの順番のためだけ**。`ReferenceOutputAssembly="false"`） |
| 実行 | `$env:WEBDEZA_UITEST = "1"; dotnet test WebDeza.UiTests -c Release --no-build`（README 参照） |
| 関連する設計書 | webDeza 設計書 6.5 |

## 1. 安全のための仕組み

マウスとキーボードを本当に動かすので、普段のテストや CI で動かないようにし、動かすときも利用者の環境を壊さないようにしている。

| 仕組み | 場所 | 内容 |
|---|---|---|
| 実行の許可 | `UiFactAttribute` | `[UiFact]` を付けたテストは、環境変数 `WEBDEZA_UITEST=1` が無ければスキップされる |
| 並列にしない | `AssemblyInfo.cs` | `[assembly: CollectionBehavior(DisableTestParallelization = true)]`（マウスは 1 つ） |
| マウスの歯止め | `ScreenGuard` | 画面の端から 200 px 以内にマウスを動かさない（KVM ソフト Multiplicity で操作が別の PC に移るため）。モニター単位で判定し、モニターどうしの境は端と見なさない。すべてのマウス操作はここを通す |
| 設定の退避 | `SettingsBackup`・`UiSession` | テストの前に 2 つのアプリの `settings.json` を退避し、後で戻す。途中で落ちて戻せなかったときは、次の実行で先に戻してから退避し直す。webDeza の設定は `WebDezaSettings.Reset` で決め、表示の言語を `ja` にし（ボタンやメニューを日本語の名前で探すため）、保存とフィルターのプリセットを空にする。保存とフィルターのプリセットは空にする |
| D&D の取り消し | `FileDrag` | Esc を送らず、ドラッグ元の `QueryContinueDrag` で取り消す（キーをほかのアプリに送らないため） |

## 2. フォルダ

| フォルダ | 内容 |
|---|---|
| `Infrastructure/` | テストの土台（下の表） |
| `Scenarios/` | 手動テストの観点ごとのテスト。`T01ProtectOriginalTests`〜`T20SeparationTests`（T08 は `T08ZoomTests`。ステータスバーの倍率の操作だけ）・`T25SettingsTests`（設定の管理。既定値に戻す・2 つのプリセット・書き出しと読み込み）・`T26ThemeTests`（テーマ。起動するとダーク・メニューでライトにするとその場で明るくなり、起動し直してもライト・設定に値が無いとダーク）（webDeza）、`R02CoverCropperTests`（CoverCropper） |
| `InfrastructureTests/` | 土台そのもののテスト（歯止め・退避・画素の比較・テスト画像など）。こちらは画面を動かさないので普段も実行される |

### Infrastructure の主なクラス

| クラス | 内容 |
|---|---|
| `UiTestEnvironment` | 実行するか（環境変数）、exe の場所（csproj がアセンブリに書いたリポジトリのルートとビルド構成から決める）、テスト画像・出力先のフォルダ |
| `UiSession`・`UiCollection`・`UiTestBase` | xUnit のコレクションフィクスチャ。テスト画像の用意と設定の退避を 1 回で済ませる。`UiTestBase` はシナリオの基底クラス |
| `AppDriver` | exe を起動し、UIA3 で操作する汎用の部分（メニュー・ボタン・入力欄・ダイアログ・待ち合わせ）。`MenuChecks` は、サブメニューの項目のチェックの状態を読む |
| `WebDezaApp`・`CoverCropperApp`・`ExportDialog` | アプリごと・ダイアログの操作（ページオブジェクト） |
| `Checks` | 確認を 1 行ずつ行い、失敗しても止めずに最後にまとめて失敗にする（1 回が長いので、NG を全部見られるように）。出力に `[OK]` / `[NG]` |
| `Waits` | 画面の状態を待つ（一時的な例外は無視） |
| `Pixels` | 画面のキャプチャ・保存したファイルの画素の比較。`Brightness`（明るさの平均）は、`WebDezaApp.ChromeBrightness`（メインウィンドウの上の帯の明るさ）でテーマを見分けるのに使う |
| `TestImageFactory`・`TestImageCache` | テスト画像（約 100 MB）をテストの中で作る（リポジトリに入れない）。乱数の種を固定して毎回同じに |
| `Native`・`Dpi` | Win32 の呼び出し。操作するスレッドを Per-Monitor V2 にして、座標を物理ピクセルでそろえる |
| `StaThread` | WPF の描画と WIC を STA で使う |

## 3. シナリオの書き方

```csharp
[Collection(UiCollection.Name)]
public sealed class T12UndoTests(ITestOutputHelper output) : UiTestBase(output)
{
    [UiFact]
    [Trait("No", "T12")]                       // --filter No=T12 で 1 つだけ実行できる
    public void T12_UndoRedo_...()
    {
        var app = OpenInWebDeza(UiTestEnvironment.Image("formats", "sample.png"));
        app.Driver.Menu("フィルター", "ぼかし");
        WebDezaApp.SetSlider(app.FilterParameter("半径"), 5);
        AppDriver.Invoke(AppDriver.ById(app.FilterSection(), "FilterApplyButton")!);
        Check.That("T12 …手順の文…", 条件, 実際の値の説明);
        // …
        Check.AssertAll();
    }
}
```

- コントロールは `x:Name`（= AutomationId）・表示名・コントロールの種類で探す。アプリの XAML の名前を変えると、ここが壊れる。
- `Check.That` の 1 つ目の引数は手動テスト手順の文。結果の出力をそのまま手動テストの記録に使える。
- 操作の注意（メニューの項目は開いている間だけツリーにある、コンボボックスはマウスで選ぶ、矢印キーは拡張キーの印を付けて送る など）は、設計書 6.5 にまとまっている。

## 4. 実行の前に

- webDeza と CoverCropper を閉じておく。
- `dotnet build CoverCropper.slnx -c Release` でビルドしておく（テストは exe を起動するだけで、ビルドはしない）。
- 利用者が PC から離れているときに実行する（マウスが勝手に動く）。
- 画面のキャプチャは `%TEMP%\webDeza-uitest\shots` に残る。
