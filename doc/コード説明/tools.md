# tools（開発用ツール）のコード説明

ソリューション（`CoverCropper.slnx`）には入っていない、手で実行する開発用のコンソールアプリ 2 つと、シェルスクリプト 1 つ。CI は IconGenerator だけをビルドする（実行はしない）。

| ツール | 内容 | 実行（リポジトリ直下で） |
|---|---|---|
| `tools/IconGenerator` | アプリのアイコン（`CoverCropper/Assets/AppIcon.ico`・`WebDeza/Assets/AppIcon.ico`）を描いて作る | CoverCropper は `dotnet run --project tools/IconGenerator -- CoverCropper/Assets`、webDeza は `dotnet run --project tools/IconGenerator -- WebDeza/Assets <プレビューの出力先> --app webdeza` |
| `tools/BaselineGenerator` | CoverCropper の回帰テストの基準ファイル（`CoverCropper.Tests/Baseline`）を作る | `dotnet run --project tools/BaselineGenerator -c Release -- CoverCropper.Tests/Baseline` |
| `tools/notices/build-notices.sh` | webDeza のライセンス表示（`WebDeza/ThirdPartyNotices.txt`）を作る | Git Bash で `bash tools/notices/build-notices.sh` |

2 つのアプリは、どちらも `Program.cs` 1 つだけで、`static int Main(string[] args)` から始まる（トップレベルステートメントではない）。

## 1. IconGenerator

- 参照なし（WPF だけ使う）。
- WPF の `DrawingVisual` + `RenderTargetBitmap` でアイコンを描く。`--app covercropper|webdeza`（省略すると covercropper）で、描く関数を選ぶ。
  - `DrawCoverCropper`: 「風景写真の上に 4:3 の切り抜き枠、枠外は暗く、四隅に白い L 字ハンドル」。
  - `DrawWebDeza`: 「夕焼けの写真の右下を選択範囲（白い点線）で囲み、その中をモザイクにする。太陽が選択範囲の縁にまたがる」。モザイクの色は、写真だけを 256 px で描いた画像から、ブロックごとの平均を取る（`RenderScene`・`Average`）。
- 座標は 256×256 の設計空間で書き、小さいサイズ（16〜48 px など）では枠をピクセル境界に合わせた専用のレイアウトを使う（にじみ防止）。
- 16・20・24・32・40・48・64・96・128・256 px の 10 サイズを PNG にエンコードし、**ICO のファイル形式を `BinaryWriter` で自分で書く**（PNG 圧縮のエントリ。Vista 以降で使える）。ICO の書き方の参考になる。
- 第 2 引数でプレビュー画像（`AppIcon_preview.png`）の出力先を指定できる。

## 2. BaselineGenerator

- CoverCropper を参照し、CoverCropper のサービス（`ImageLoader`・`ImageResizer`・`ImageCropper`・`JpegSaver`）を `MainViewModel` と同じ順番で呼ぶ。
- 入力画像は、リサイズの補間の違いが画素に出るように作った模様（グラデーション・市松・1 px の斜め線・円の縁）。透過・パレット（216 色）・16 bit グレー・TIFF の EXIF Orientation = 6 の版も作る。
- 入力は可逆の形式（PNG・TIFF・GIF）だけ。JPEG は OS のコーデックで展開結果が変わりうるため。
- 出力先に既に基準ファイルがあるときは `--force` が無いと止まる。**載せ替えた後の今は、実行しない**（`CoverCropper.Tests/Baseline/README.md`）。

「変更の前に今の出力を保存しておき、変更の後に一致を確かめる」という回帰テストの作り方の参考になる。

## 3. notices（build-notices.sh）

- StoreReleaseKit のひな形（`templates/tools/notices/build-notices.sh`）から、webDeza の配布物に入るもの（CommunityToolkit.Mvvm の `License.md` と、付録の `ThirdPartyNotices.txt`）の節だけを残したもの。パッケージのファイルは `%USERPROFILE%\.nuget\packages` から読むので、先に一度ビルドしておく。
- 先頭に BOM を付け、最後に `sed` で改行を CRLF にして書く（メモ帳で開くため）。スクリプト自身は LF でないと bash で動かないので、`.gitattributes` で `*.sh` を `eol=lf` にしている。
- パッケージを足したり更新したりしたら、一覧・見出し・パッケージのフォルダのバージョンを書き換えて実行し直す（`WebDeza/doc/BuildGuide.md`）。`WebDeza.Tests` の `ThirdPartyNoticesTests` が、csproj の `PackageReference` とファイルの中身を見比べる。
