# CoverCropper.Tests（CoverCropper の単体テスト）のコード説明

CoverCropper のサービスの単体テストと、共通エンジンへ載せ替える前後で出力が変わらないことを確かめる回帰テスト。

| 項目 | 内容 |
|---|---|
| 種類 | xUnit のテスト（`net10.0-windows`・`UseWPF`） |
| 参照 | CoverCropper |
| 実行 | `dotnet test CoverCropper.Tests` |
| 関連する設計書 | CoverCropper 設計書 5.1、webDeza 設計書 5.5・6.3 |

## 1. ファイル

| ファイル | 対象 | 主な内容 |
|---|---|---|
| `ImageResizerTests.cs` | `ImageResizer` | 設計書の例（U01〜U07）どおりの大きさになるか。乱数の大きさでも枠が必ず収まるか |
| `ImageCropperTests.cs` | `ImageCropper` | `Clamp`・`Center`（U08・U09）、切り出しの大きさと位置（U10） |
| `ImageLoaderTests.cs` | `ImageLoader` | 透過の白背景合成、DPI を 96 にそろえる、グレー・BMP・GIF の変換、EXIF 回転、**元ファイルを変えない・ロックしない**、`ApplyOrientation` の 8 通り |
| `JpegSaverTests.cs` | `JpegSaver` | 1024×768 の JPEG を書き一時ファイルを残さない（U13）、既にあるファイルを上書きしない、品質でファイルサイズが変わる |
| `OutputFileNamerTests.cs` | `OutputFileNamer` | 名前の形式と `_2`, `_3` の付け方 |
| `SettingsServiceTests.cs` | `SettingsService` | 読み書き・壊れたファイル |
| `BaselineRegressionTests.cs` | 読み込み → リサイズ → 切り抜き → 保存 | 基準ファイルとの一致 |
| `TestImages.cs` | 補助 | グラデーション・単色の `BitmapSource` を作る、ファイルに保存する、1 画素を読む。一時フォルダ `TempFolder`（`IDisposable`）もここ |
| `Baseline/` | データ | 基準ファイル（入力と期待値）。説明は `Baseline/README.md` |

テストメソッドのコメントの `U01` などは、CoverCropper 設計書 5.1 のテスト番号。

## 2. 回帰テスト（BaselineRegressionTests）

- 入力（`Baseline/inputs/`）は、`tools/BaselineGenerator` で作った決まった模様の画像 9 種類（横長・縦長・拡大・透過・EXIF 回転・パレット・16 bit グレーなど）。
- 載せ替える前の CoverCropper の結果（`Baseline/expected/` の `.loaded.png`・`.resized.png`・`.output.jpg`）と、今の結果を比べる。
- JPEG はコーデックの違いで結果が変わりうるので 2 段で比べる: ①同じ画素をこの環境で品質 85 でエンコードした参照とバイト一致 ②参照が保存済みの JPEG と一致する環境なら、保存済みともバイト一致。
- **基準ファイルは作り直さない。** 作り直すと「今の実装」を基準にしてしまい、比べる意味が無くなる。
- `.resized.png` は `WebDeza.Imaging.Tests` からもリンクで参照され、エンジンの `Resize` の確認（E07）に使われている。

csproj の `<None Include="Baseline\**" CopyToOutputDirectory="PreserveNewest" />` で、基準ファイルをテストの出力フォルダにコピーしている。

## 3. 参考になる書き方

- **`[Theory]` + `[InlineData]`** で設計書の例をそのまま表にする（`ImageResizerTests`）。
- **`using var temp = new TempFolder();`** で一時フォルダを作り、テストの終わりに消す（ファイルを扱うテスト）。同じ形の `TempFolder` が、ほかのテストプロジェクトにもそれぞれある。
- **元ファイルを変えないことのテスト**: 読み込みの前後でファイルの SHA-256 と更新日時を比べ、読み込み後にリネームできること（ロックが残っていない）を確かめる（`Load_DoesNotModifyOrLockSourceFile`）。
