# コード説明（索引）

CoverCropper ソリューション（`CoverCropper.slnx`）のコードを、プロジェクトごとに説明した文書。今後のプログラミングで「どこに何があるか」「どう書かれているか」「どう足すか」を引くためのもの。

機能や画面の仕様は設計書にある。この文書はコードの側から見た説明で、設計書の節を参照する。

- `WebDeza/doc/webDeza_設計書.md` — webDeza・MCP サーバー・共通エンジンの設計
- `CoverCropper/doc/CoverCropper_設計書.md` — CoverCropper の設計
- リポジトリ直下の `README.md` — 使い方・ビルド・テストの実行

## プロジェクトの一覧

| 文書 | プロジェクト | 種類 | ひとことで |
|---|---|---|---|
| [WebDeza.Imaging.md](WebDeza.Imaging.md) | WebDeza.Imaging | ライブラリ | 画像処理エンジン（画像の型・操作・フィルター・形式の仕組み・保存・履歴）。WPF に依存しない |
| [WebDeza.Imaging.Wic.md](WebDeza.Imaging.Wic.md) | WebDeza.Imaging.Wic | ライブラリ | WIC で読み書きする標準の 10 形式と、`BitmapSource` との変換 |
| [WebDeza.Core.md](WebDeza.Core.md) | WebDeza.Core | ライブラリ | 設定・ログ・出力ファイル名など、画像処理以外の共通部品 |
| [WebDeza.Modules.md](WebDeza.Modules.md) | WebDeza.Modules | ライブラリ | 形式とフィルターの登録（webDeza と MCP サーバーで共用） |
| [WebDeza.md](WebDeza.md) | WebDeza | WPF アプリ | webDeza 本体（編集ソフト） |
| [CoverCropper.md](CoverCropper.md) | CoverCropper | WPF アプリ | 表紙画像の簡易切り抜きツール |
| [WebDeza.Mcp.md](WebDeza.Mcp.md) | WebDeza.Mcp | コンソール | webDeza の MCP サーバー |
| [WebDeza.Imaging.Tests.md](WebDeza.Imaging.Tests.md) | WebDeza.Imaging.Tests | テスト | エンジンと WIC プラグインの単体テスト |
| [WebDeza.Tests.md](WebDeza.Tests.md) | WebDeza.Tests | テスト | webDeza と WebDeza.Core の単体テスト |
| [CoverCropper.Tests.md](CoverCropper.Tests.md) | CoverCropper.Tests | テスト | CoverCropper の単体テストと回帰テスト |
| [WebDeza.Mcp.Tests.md](WebDeza.Mcp.Tests.md) | WebDeza.Mcp.Tests | テスト | MCP サーバーのテスト |
| [WebDeza.UiTests.md](WebDeza.UiTests.md) | WebDeza.UiTests | テスト | 2 つのアプリの UI テスト（FlaUI。普段はスキップ） |
| [tools.md](tools.md) | tools/IconGenerator・tools/BaselineGenerator・tools/notices | コンソール・Git Bash | アイコン・回帰テストの基準ファイル・webDeza のライセンス表示を作る開発用ツール（ソリューション外） |

## 参照の関係

| プロジェクト | 参照するプロジェクト |
|---|---|
| WebDeza.Imaging | なし（.NET の標準ライブラリだけ） |
| WebDeza.Core | なし（.NET の標準ライブラリだけ） |
| WebDeza.Imaging.Wic | WebDeza.Imaging |
| WebDeza.Modules | WebDeza.Imaging・WebDeza.Imaging.Wic |
| WebDeza | WebDeza.Imaging・WebDeza.Imaging.Wic・WebDeza.Core・WebDeza.Modules |
| WebDeza.Mcp | WebDeza.Imaging・WebDeza.Core・WebDeza.Modules |
| CoverCropper | WebDeza.Imaging・WebDeza.Imaging.Wic・WebDeza.Core（Modules は使わない） |

- 下の層ほど依存が少ない。**エンジン（WebDeza.Imaging）と Core は WPF を参照しない**ので、画面の無い MCP サーバーからも使える。
- WPF・WIC を直接使うのは WebDeza.Imaging.Wic と、2 つのアプリだけ（MCP サーバーは、WebDeza.Modules 経由で WIC の形式を使う）。
- テストのプロジェクトは、それぞれの対象を参照する（WebDeza.UiTests はビルドの順番のためだけに 2 つのアプリを参照し、exe を起動して操作する）。

## 読む順番のおすすめ

1. [WebDeza.Imaging.md](WebDeza.Imaging.md) の 1 章「設計の考え方」— リポジトリ全体の約束ごと（画像は不変、元画像を変えない仕組み、登録で増やす）
2. [CoverCropper.md](CoverCropper.md) — 小さな WPF + MVVM アプリの全体像。エンジンの使われ方も分かる
3. [WebDeza.md](WebDeza.md) — 大きな WPF アプリ。特に 4.4「編集の確定」と 5 章「保存」
4. [WebDeza.Mcp.md](WebDeza.Mcp.md) — 同じエンジンを画面の無いプログラムから使う例

## リポジトリ全体で共通の書き方

コードを書くときに合わせておくとよい、このリポジトリの習慣。

| 項目 | 書き方 |
|---|---|
| ターゲット | .NET 10（`net10.0` / `net10.0-windows`）、x64、`Nullable` と `ImplicitUsings` を有効 |
| コメント | 日本語の XML ドキュメントコメント（`/// <summary>`）。設計書の節（「設計書 F-06」）やメッセージ番号（M28）を書いて、設計と対応させる |
| 引数の確認 | メソッドの先頭で `ArgumentNullException.ThrowIfNull` などのガード節 |
| 例外 | `catch (Exception ex) when (ex is IOException or …)` で絞る。アプリはプラグイン（フィルター・形式）の例外で落ちないよう、ログに書いてメッセージを出す |
| 不変のデータ | `record`・`readonly record struct`・`sealed class` で不変にし、`With` で変えたものを返す |
| 純粋関数 | 計算（範囲・配置・表示倍率など）は static の純粋関数に切り出し、画面無しでテストする |
| 非同期 | 重い処理は `Task.Run`。UI の状態は UI スレッドだけで触る。古い結果は捨てる（世代番号・参照の比較） |
| MVVM | CommunityToolkit.Mvvm（`[ObservableProperty]`・`[RelayCommand]`）。DI コンテナーは使わず、`App.OnStartup` で組み立てる。テストのために、依存はインターフェースかデリゲートで差し替えられるようにする |
| 差し替え口 | 時刻は `TimeProvider`、ファイルの有無は `Func<string, bool>`、ダイアログは `IDialogService` |
| テスト | xUnit。`[Theory]` + `[InlineData]` で設計書の例を表にする。一時フォルダは `TempFolder`（`IDisposable`） |
| 画面の文字列 | webDeza とエンジン・WIC プラグインの利用者に見える文字は、プロジェクトの `Resources/Strings.resx`（英語）と `Strings.ja.resx`（日本語）に書き、コードや XAML に直接書かない（webDeza 設計書 F-16）。プログラムの誤りで出る例外の文とコメントは日本語でよい。CoverCropper・WebDeza.Core・MCP サーバー自身の文は日本語のまま。テストは `TestCulture` で表示言語を日本語に固定し、英語はそのスレッドだけ切り替えて確かめる |
