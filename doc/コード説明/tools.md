# tools（開発用ツール）のコード説明

ソリューション（`CoverCropper.slnx`）には入っていない、手で実行する開発用のコンソールアプリ 2 つ。CI は IconGenerator だけをビルドする（実行はしない）。

| ツール | 内容 | 実行（リポジトリ直下で） |
|---|---|---|
| `tools/IconGenerator` | CoverCropper のアイコン（`CoverCropper/Assets/AppIcon.ico`）を描いて作る | `dotnet run --project tools/IconGenerator -- CoverCropper/Assets` |
| `tools/BaselineGenerator` | CoverCropper の回帰テストの基準ファイル（`CoverCropper.Tests/Baseline`）を作る | `dotnet run --project tools/BaselineGenerator -c Release -- CoverCropper.Tests/Baseline` |

どちらも `Program.cs` 1 つだけで、`static int Main(string[] args)` から始まる（トップレベルステートメントではない）。

## 1. IconGenerator

- 参照なし（WPF だけ使う）。
- WPF の `DrawingVisual` + `RenderTargetBitmap` でアイコンを描く。デザインは「風景写真の上に 4:3 の切り抜き枠、枠外は暗く、四隅に白い L 字ハンドル」。
- 座標は 256×256 の設計空間で書き、小さいサイズ（16〜48 px など）では枠をピクセル境界に合わせた専用のレイアウトを使う（にじみ防止）。
- 16・20・24・32・40・48・64・96・128・256 px の 10 サイズを PNG にエンコードし、**ICO のファイル形式を `BinaryWriter` で自分で書く**（PNG 圧縮のエントリ。Vista 以降で使える）。ICO の書き方の参考になる。
- 第 2 引数でプレビュー画像（`AppIcon_preview.png`）の出力先を指定できる。

## 2. BaselineGenerator

- CoverCropper を参照し、CoverCropper のサービス（`ImageLoader`・`ImageResizer`・`ImageCropper`・`JpegSaver`）を `MainViewModel` と同じ順番で呼ぶ。
- 入力画像は、リサイズの補間の違いが画素に出るように作った模様（グラデーション・市松・1 px の斜め線・円の縁）。透過・パレット（216 色）・16 bit グレー・TIFF の EXIF Orientation = 6 の版も作る。
- 入力は可逆の形式（PNG・TIFF・GIF）だけ。JPEG は OS のコーデックで展開結果が変わりうるため。
- 出力先に既に基準ファイルがあるときは `--force` が無いと止まる。**載せ替えた後の今は、実行しない**（`CoverCropper.Tests/Baseline/README.md`）。

「変更の前に今の出力を保存しておき、変更の後に一致を確かめる」という回帰テストの作り方の参考になる。
