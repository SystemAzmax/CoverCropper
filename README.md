# webDeza と CoverCropper

Windows 用の画像ツールを 2 つと、webDeza の MCP サーバーを収めたリポジトリです。どれも、同じ画像処理エンジン（`WebDeza.Imaging`）を使います。

| アプリ | 内容 |
|---|---|
| [webDeza](#webdeza)（ウェブデザ） | Web 用の画像を編集するソフト。全体や選択範囲へのフィルター・切り抜き・回転などをして、ファイルサイズと画質を確かめながら保存する |
| [CoverCropper](#covercropper) | ホームページの表紙（カバー）画像を作る、簡易画像切り抜きツール。1024×768 px・JPEG に固定 |
| [webDeza MCP サーバー](#webdeza-mcp-サーバー) | Claude Code などの AI（MCP クライアント）から、webDeza と同じ画像処理（開く・見る・フィルター・切り抜き・回転・反転・画像サイズの変更・保存）を使うための、画面の無いプログラム |

どれも、元の画像ファイルは読み込むだけで、変更・上書きしません。外部とも通信しません（MCP サーバーは、起動した MCP クライアントとだけ、標準入出力でやり取りします）。

## webDeza

画像を開き、画像の全体か、矩形で選択した範囲に、ぼかしなどの処理をかけます。仕上げた画像は、保存のダイアログで**保存したときのファイルサイズと、圧縮後の見た目を確かめながら**、形式と画質を決めて保存します。

### 主な機能

- 画像を開く: 「開く」（Ctrl+O。複数選択可）、ドラッグ＆ドロップ（ファイル・フォルダ）、コマンドライン引数
  - 対応形式: JPEG / PNG / BMP / TIFF / GIF / JPEG XR / ICO / WebP / HEIF / AVIF（WebP・HEIF・AVIF は、Windows に拡張機能が入っている場合）
  - EXIF の向きを反映し、透過は保ったまま扱う（キャンバスでは市松模様の上に表示）
- 複数の画像を、画像ごとの子ウィンドウで並べる（同時に 50 枚まで）。重ねて表示・並べて表示・最大化、Ctrl+Tab で切り替え
- ズーム（ホイール・Ctrl++ / Ctrl+-・全体表示 / 100%。ステータスバーのスライダーと、倍率を数値で入れる入力欄）とパン（手のひら・中ボタン・Space+ドラッグ）。100% は画面の 1 物理ピクセルが画像の 1 px
- 矩形の選択範囲: ドラッグ・ハンドル・矢印キー・数値の入力。比率（自由 / 元画像と同じ / 1:1 / 4:3 / 3:2 / 16:9 / カスタム）と縦横の入れ替え
- 編集
  - 選択範囲で切り抜き（Ctrl+Shift+X）
  - 右・左に 90° 回転、左右反転・上下反転、画像サイズの変更
  - フィルター（ぼかし・明度・コントラスト調整・ガンマ・レベル補正・色相・彩度調整・シャープ・ノイズ除去・モザイク・カラー合成・ラスタ効果・レンガ模様）を、選択範囲か画像全体にかける。値を変えている間はプレビューを表示し、［適用］で確定する（レンガ模様は、選んだらすぐにプレビューを表示する）
  - 調整する値の無いフィルター（セピア調・グレイスケール・ネガポジ反転（Ctrl+I）・エンボス・エッジ抽出・CG原画調変換）は、メニューから選ぶとすぐに選択範囲か画像全体にかかる
  - 元に戻す / やり直し（Ctrl+Z / Ctrl+Y。画像ごとに 50 段まで）
- 保存（Ctrl+E）: 保存のダイアログで形式とオプションを選ぶ
  - 保存できる形式: JPEG（品質）/ PNG（インターレース）/ BMP / TIFF（圧縮）
  - 設定を変えるたびに、保存したときのファイルサイズを表示する（表示したサイズと、保存したファイルのサイズは一致する）
  - 圧縮前と圧縮後を並べて比較できる（ズーム・パンは左右で連動）
  - JPEG はファイルサイズの上限（KB）を指定でき、上限に収まるいちばん高い品質を探して使う
  - 透過を保てない形式では、透過部分を背景色で塗る。メタデータ（撮影日時・位置情報など）は書き込まない
  - ファイル名は `元ファイル名_yyyyMMdd_HHmmss.拡張子` で、出力先フォルダに保存する。同名がある場合は `_2`, `_3` … を付け、既存のファイルは上書きしない
- すべて保存（Ctrl+Shift+E）: 開いているすべての画像を、同じ設定で 1 件ずつ保存する（進捗の表示と中止）
- プリセット: 保存の設定（形式・オプション・品質の決め方と上限・背景色）と、フィルターの値に名前を付けて保存し、選ぶだけで呼び出す（それぞれ 100 件まで）
- 設定の管理（［ファイル］→［設定］）: 項目のまとまり（ウィンドウの位置と大きさ・出力先と「開く」のフォルダ・保存の設定・選択範囲の比率・2 つのプリセット）を選んで既定値に戻す。設定（ウィンドウと表示の言語を除く）をファイルに書き出し、別の PC などで、まとまりを選んで読み込む
- 表示の言語: 日本語と英語。はじめは Windows の表示言語が日本語なら日本語、それ以外は英語で起動し、［表示］→［言語 (Language)］で選ぶと次の起動から切り替わる（英語の使い方ガイドは [UserGuide.md](https://github.com/SystemAzmax/webDeza/blob/main/docs/UserGuide.md)）
- テーマ（画面の明暗）: はじめはダーク。［表示］→［テーマ］でダーク・ライト・Windows の設定に合わせるを選ぶと、その場で切り替わる（ワークスペースとキャンバスの灰色は明暗によらず同じ）

減色（GIF・PNG8 など 256 色以下への変換）は行いません。

画面の説明や困ったときの対処は、[使い方ガイド](https://github.com/SystemAzmax/webDeza/blob/main/docs/UserGuide_ja.md) にまとめています（利用者向けのガイドとお問い合わせの窓口は、公開リポジトリ [SystemAzmax/webDeza](https://github.com/SystemAzmax/webDeza) に置いています）。

形式・フィルター・道具は、登録を 1 行足すだけで、画面のコードを変えずに増やせます（設計書 1.3）。形式とフィルターは `WebDeza.Modules/ImagingModules.cs`（webDeza と MCP サーバーで共用。足したものは MCP サーバーでも使える）、道具は `WebDeza/Composition/AppModules.cs` に登録します。

## webDeza MCP サーバー

Claude Code などの AI（MCP クライアント）から、webDeza と同じ画像処理を使うためのプログラム（`webDeza.Mcp.exe`）です。画面は出しません。MCP クライアントが子プロセスとして起動し、標準入出力でやり取りします（クライアントを終えると、一緒に終わります）。webDeza 本体を起動していなくても動き、webDeza の画面・設定・開いている画像とはつながりません。

AI に「`D:\photos\top.jpg` を開いて、左上の 400×300 にぼかしをかけて、200 KB 以下の JPEG で `D:\out` に保存して」のように頼むと、AI が下のツールを順に呼んで行います。

### Claude Code に登録する

配布用ビルド（下の「ビルドとテスト」、または CI の成果物 `webDeza-mcp-win-x64`）のフォルダを置き、その中の `webDeza.Mcp.exe` のフルパスを指定して登録します。

```
claude mcp add webdeza -- "C:\Tools\webDeza-mcp\webDeza.Mcp.exe"
```

- 登録できたかは `claude mcp list` で確かめます（`webdeza` が Connected になる）。外すときは `claude mcp remove webdeza`。
- ほかのプロジェクトでも使うときは、`--scope user` を付けて登録します。
- .NET 10 デスクトップランタイムが要ります（webDeza と同じ）。

### ツール

| ツール | すること |
|---|---|
| `list_formats` | 開ける・保存できる形式と、形式ごとのオプション（JPEG の品質など）の一覧 |
| `list_filters` | フィルターと、そのパラメーター（種類・範囲・既定値）の一覧 |
| `open_image` | 画像ファイルを開いて（メモリに読むだけ）、ID（`img1`・`img2`…）と大きさなどを返す。同時に 50 枚まで |
| `list_images` | 開いている画像の一覧 |
| `view_image` | 今の画像を PNG で返す（AI が見る）。長辺が `maxSize`（64〜2048、既定 1024）を超えるときだけ縮める。範囲を指定できる |
| `close_image` | 画像を閉じる（保存していない編集があっても確かめない） |
| `apply_filter` | 画像の全体か範囲に、フィルターをかける |
| `crop` | 範囲で切り抜く |
| `transform` | 右・左に 90° 回転、左右反転、上下反転 |
| `resize` | 幅と高さ（px）に変える（縦横比は保たない。Lanczos3） |
| `undo`・`redo` | 編集を 1 段元に戻す・やり直す（画像ごとに 50 段まで） |
| `estimate_size` | 保存したときのファイルサイズを、ファイルに書かずに計算する（保存したファイルのサイズと一致する） |
| `save_image` | 新しいファイルに保存する。保存先はパス（`outputPath`）か、フォルダ（`outputFolder`。名前は `元ファイル名_yyyyMMdd_HHmmss.拡張子`） |

- パスは絶対パスで指定します。範囲は画像のピクセル座標の `{x, y, width, height}` で、画像からはみ出すとエラーになります。
- 編集はメモリの中だけで行い、`save_image` までファイルには書きません。サーバーが終わると、開いていた画像と編集は消えます。
- 保存は webDeza と同じ処理で、既にあるファイルと、開いている画像の元ファイルには書きません（上書きしない）。形式・オプション・ファイルサイズの上限（`maxBytes`。JPEG だけ）・背景色（透過を保てない形式のとき）は、毎回引数で指定します（省略すると、形式の既定値・上限なし・白）。
- パラメーターとオプションの範囲外の数値は範囲に丸め、使った値を結果に返します。無いキー・種類に合わない値はエラーにします。エラーは、理由を日本語の文で返します。
- 言語の設定は持たず、Windows の表示言語に従います。フィルターと形式の名前・パラメーターの名前と、エンジンから来るエラーの文（対応していない形式など）は、Windows の表示言語が日本語でなければ英語になります。ツールの説明は日本語です。

## CoverCropper

ホームページの表紙（カバー）画像を作るための Windows 用の簡易画像切り抜きツールです。

画像を読み込むと比率を保ったまま自動でリサイズし、**1024×768 px** の枠を好きな位置に動かして切り抜き、**JPEG（品質85）** で登録フォルダに保存します。

### 主な機能

- ドラッグ＆ドロップ / 「開く」（Ctrl+O）で画像を読み込み
  - 対応形式: JPG / PNG / BMP / GIF / TIFF / WebP（WebP は OS のコーデックがある場合）
  - EXIF の回転情報を反映、透過部分は白で合成
- 比率維持リサイズ（横1024基準。縦が768未満になる場合は縦768基準）
- 切り抜き枠の移動: マウスドラッグ、矢印キー（1px）、Shift+矢印キー（10px）、Home（中央に戻す）
- 保存（Ctrl+S）: `元ファイル名_yyyyMMdd_HHmmss.jpg`。同名がある場合は `_2`, `_3` … を付け、既存ファイルは上書きしない
- 元画像ファイルは読み込むだけで、変更・上書きしない

## 動作環境

- Windows 10 / 11（64bit）
- .NET 10 デスクトップランタイム

## ビルドとテスト

```
dotnet build CoverCropper.slnx
dotnet test CoverCropper.slnx
```

配布用ビルド:

```
dotnet publish WebDeza/WebDeza.csproj -c Release -r win-x64 --self-contained false
dotnet publish CoverCropper/CoverCropper.csproj -c Release -r win-x64 --self-contained false
dotnet publish WebDeza.Mcp/WebDeza.Mcp.csproj -c Release -r win-x64 --self-contained false
```

GitHub Actions の CI（`.github/workflows/ci.yml`）は、main へのプッシュとプルリクエストで、ビルド・テスト・配布用ビルドを行い、成果物 `webDeza-win-x64`・`CoverCropper-win-x64`・`webDeza-mcp-win-x64`・`test-results` を残します。

webDeza のバージョンの上げ方と、ライセンス表示（`WebDeza/ThirdPartyNotices.txt`）の更新のしかたは、[webDeza のビルド方法](WebDeza/doc/BuildGuide.md) を参照してください。

### UI テスト

`WebDeza.UiTests` は、ビルドした 2 つのアプリの exe を起動し、マウスとキーボードを実際に動かして画面を操作するテストです（FlaUI）。PC を使っている間は実行できないので、環境変数 `WEBDEZA_UITEST=1` があるときだけ実行し、無いとき（普段の `dotnet test` と CI）はスキップされます。

```powershell
dotnet build CoverCropper.slnx -c Release
$env:WEBDEZA_UITEST = "1"
dotnet test WebDeza.UiTests -c Release --no-build
dotnet test WebDeza.UiTests -c Release --no-build --filter No=T04   # 観点を 1 つだけ
```

- webDeza と CoverCropper は閉じておきます。2 つのアプリの設定（`settings.json`）はテストの前に退避し、終わったら戻します。
- テスト画像は初回に `%TEMP%\webDeza-uitest\images` に作ります（数分かかります）。画面のキャプチャは `%TEMP%\webDeza-uitest\shots` に残ります。
- マウスは、画面の端から 200 px 以内には動かしません（モニターどうしの境は端と見なさず、モニターの無い所との境は端と見なします）。

## フォルダ構成

| パス | 内容 |
|---|---|
| `WebDeza/` | webDeza 本体（WPF / MVVM） |
| `WebDeza/doc/` | webDeza の設計書・実装計画書・手動テスト手順・ビルド方法 |
| `WebDeza.Tests/` | webDeza と WebDeza.Core の単体テスト（xUnit） |
| `WebDeza.UiTests/` | webDeza と CoverCropper の UI テスト（xUnit / FlaUI。exe を起動して画面を操作する） |
| `WebDeza.Imaging/` | 画像処理エンジン（画像データ・編集処理・フィルター・形式の仕組み・保存。WPF に依存しない） |
| `WebDeza.Imaging.Wic/` | 標準の形式プラグイン（WIC で画像ファイルを読み書きする） |
| `WebDeza.Imaging.Tests/` | エンジンと標準の形式プラグインの単体テスト（xUnit） |
| `WebDeza.Modules/` | 形式とフィルターの登録（webDeza と MCP サーバーで共用） |
| `WebDeza.Mcp/` | webDeza MCP サーバー（画面なし。標準入出力で MCP クライアントとやり取りする） |
| `WebDeza.Mcp.Tests/` | MCP サーバーの単体テスト（xUnit。1 件は exe を起動して、MCP クライアントとしてやり取りする） |
| `WebDeza.Core/` | アプリ共通の部品（設定・ログ・出力ファイル名など。2 つのアプリと MCP サーバーで使う） |
| `CoverCropper/` | CoverCropper 本体（WPF / MVVM） |
| `CoverCropper/doc/` | CoverCropper の設計書 |
| `CoverCropper.Tests/` | CoverCropper の単体テスト（xUnit） |
| `tools/IconGenerator/` | アプリアイコン（CoverCropper・webDeza）の生成ツール |
| `tools/notices/` | webDeza のライセンス表示（`WebDeza/ThirdPartyNotices.txt`）を作るスクリプト |
| `tools/BaselineGenerator/` | CoverCropper の画像処理を共通エンジンへ置き換える前の基準ファイル（`CoverCropper.Tests/Baseline`）を作るツール |
| `.github/workflows/` | GitHub Actions の CI |

## 設定とログ

2 つのアプリの設定とログは別の場所にあり、互いに読み書きしません。MCP サーバーは設定を持たず（webDeza の設定も読まない）、ログはファイルに書きません。

| アプリ | 設定 | ログ |
|---|---|---|
| webDeza | `%APPDATA%\webDeza\settings.json`（出力先フォルダ、保存の設定、選択範囲の比率、ウィンドウの位置、表示の言語、テーマなど） | `%APPDATA%\webDeza\logs\app.log` |
| CoverCropper | `%APPDATA%\CoverCropper\settings.json`（保存先フォルダ、ウィンドウ位置など） | `%APPDATA%\CoverCropper\logs\app.log` |
| webDeza MCP サーバー | なし（保存の形式などは、ツールの引数で毎回指定する） | 標準エラー出力（警告以上。MCP クライアントのログに出る） |
