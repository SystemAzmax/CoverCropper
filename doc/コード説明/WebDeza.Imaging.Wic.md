# WebDeza.Imaging.Wic（標準の形式プラグイン）のコード説明

エンジン（WebDeza.Imaging）の形式の仕組み（`IImageFormat`・`IImageDecoder`・`IImageEncoder`）を、Windows の WIC（WPF の `System.Windows.Media.Imaging`）で実装したもの。あわせて、`ImageBuffer` と WPF の `BitmapSource` の変換を持つ。

| 項目 | 内容 |
|---|---|
| 種類 | クラスライブラリ（`net10.0-windows`・`UseWPF`） |
| 参照 | WebDeza.Imaging |
| 参照される | WebDeza.Modules・WebDeza・CoverCropper（MCP サーバーは Modules 経由） |
| 関連する設計書 | `WebDeza/doc/webDeza_設計書.md` の 5.4 |

## 1. ファイル

| ファイル | 公開範囲 | 内容 |
|---|---|---|
| `WicFormats.cs` | public | 10 形式の登録（拡張メソッド `registry.AddWicFormats()`）と、形式 Id・オプションのキーの定数 |
| `WicDecoder.cs` | internal | WIC での読み込み |
| `WicEncoders.cs` | internal | WIC での書き出し（JPEG / PNG / BMP / TIFF） |
| `BitmapSourceConverter.cs` | public | `ImageBuffer` ⇔ `BitmapSource` の変換 |
| `Resources/Strings.resx`・`Strings.ja.resx` | internal | 保存のオプションの名前と選択肢・読むのに要るもの（Requirement）。登録したとき（`AddWicFormats`）の表示言語で決まる（webDeza 設計書 F-16） |

外から使うのは `AddWicFormats()`・定数・`BitmapSourceConverter` だけ。デコーダーとエンコーダーは `internal` で、`FormatRegistry` を通して使う。

## 2. 登録される形式（WicFormats）

| Id | 表示名 | 拡張子 | 読み | 書き | 透過 | 要るもの（Requirement） |
|---|---|---|---|---|---|---|
| `jpeg` | JPEG | .jpg .jpeg .jpe .jfif | ○ | ○ | | |
| `png` | PNG | .png | ○ | ○ | ○ | |
| `bmp` | BMP | .bmp .dib | ○ | ○ | | |
| `tiff` | TIFF | .tif .tiff | ○ | ○ | ○ | |
| `gif` | GIF | .gif | ○ | | ○ | （減色しないので書き出しなし） |
| `jxr` | JPEG XR | .jxr .wdp | ○ | | ○ | |
| `ico` | ICO | .ico | ○ | | ○ | |
| `webp` | WebP | .webp | ○ | | ○ | WebP 画像拡張機能 |
| `heif` | HEIF | .heic .heif | ○ | | | HEIF 画像拡張機能（＋ HEVC ビデオ拡張機能） |
| `avif` | AVIF | .avif | ○ | | ○ | AV1 Video Extension |

- 拡張機能が要る形式も常に登録する。読めなかったときに `UnsupportedImageFormatException.Requirement` に名前が入り、画面がメッセージ M21 で案内する。
- `WicFormat`（private のクラス）は、primary constructor で Id などを受け取るだけの薄い `IImageFormat` の実装。

書き出しのオプション（キーは設定ファイルに書かれるので変えない）:

| 形式 | キー | 種類 | 既定 |
|---|---|---|---|
| JPEG | `quality` | 整数 1〜100 | 85（`SizeTuning` の対象） |
| PNG | `interlace` | 真偽 | false |
| TIFF | `compression` | 選択 `none` / `lzw` / `zip` | `lzw` |
| BMP | なし | | |

## 3. 読み込み（WicDecoder）

`Decode(stream, ct)` の流れ:

1. 呼び出し元が STA でなければ、**STA のスレッドを新しく作って**その中で読む（`RunOnSta`）
2. `BitmapDecoder.Create(stream, PreservePixelFormat, OnLoad)` — `OnLoad` で全部読むので、stream を閉じた後は元ファイルに触れない
3. 使うフレームを選ぶ（ICO はいちばん大きい画像、ほかは 1 枚目）
4. EXIF Orientation を読む（JPEG は `/app1/ifd/{ushort=274}`、TIFF は `/ifd/{ushort=274}`。読めなければ 1）
5. `BitmapSourceConverter.FromBitmapSource` で Bgra32 の `ImageBuffer` にする
6. `Orientation.ApplyExif` で向きを直す
7. 中身から形式を判定し（`JpegBitmapDecoder` → `jpeg` など）、`DecodedImage` を返す

ポイント:

- **STA で読む理由**: HEIF などの OS 拡張機能のコーデックは、MTA のスレッド（スレッドプール）で使うと WIC の中でアクセス違反を起こし、例外として受け取れずにプロセスごと落ちる。`Task.Run` から呼ばれても安全なように、ここで STA に切り替えている。結果と例外は `ExceptionDispatchInfo` でスレッドの外に運ぶ。WPF のオブジェクトはそのスレッドの外に出さない。
- **拡張子と中身が違っても読める**: WIC が中身で判定するため。`DecodedImage.FormatId` は中身の形式になる。
- WIC の `NotSupportedException` は `UnsupportedImageFormatException` に包み直す。それ以外の例外（壊れたファイルなど）はそのまま伝える。
- `DecodeThumbnail` は今は全体を読んでから `Resize` で縮小している（速くする工夫は未実装）。

## 4. 書き出し（WicEncoder）

- `WicEncoder.Jpeg()`・`Png()`・`Bmp()`・`Tiff()` のファクトリメソッドで、オプションの記述と「オプションから WPF の `BitmapEncoder` を作る関数」を組にして作る。
- 透過を保てない形式、または不透明な画像は `Bgr24` で、透過のある画像は `Bgra32` で渡す。
- `BitmapFrame.Create(source, null, null, null)` — サムネイル・メタデータ・カラーコンテキストをすべて null にし、**位置情報などを書き込まない**。
- `output` はシークできるストリーム（`MemoryStream`・`FileStream`）にする。

新しい WIC の書き出し形式を足すときは、`WicEncoder` にファクトリメソッドを足し、`AddWicFormats` の登録で `Encode` を付けて渡す。

## 5. BitmapSourceConverter

| メソッド | 用途 |
|---|---|
| `ToBitmapSource(image)` | 表示用。Bgra32・96 DPI・`Freeze` 済み（別スレッドで作って UI に渡せる） |
| `ToBgr24BitmapSource(image)` | アルファを捨てる。不透明な画像のエンコードと CoverCropper が使う。透過のある画像は先に `Flatten` しておく |
| `FromBitmapSource(source, ct)` | どの画素形式（CMYK・グレー・16 bit・パレットなど）も `FormatConvertedBitmap` で Bgra32 にする。256 行ずつ `CopyPixels` して、巨大画像での WIC の一時メモリを抑える |

## 6. 注意

- 新しい形式を、WIC 以外の方法（別のライブラリなど）で足すときは、このプロジェクトではなく別のプロジェクトを作り、`WebDeza.Modules/ImagingModules.cs` で登録するのが設計書 1.3 の想定。
- `ToBitmapSource` は `ImageBuffer.Pixels` をコピーして `BitmapSource` を作る（`BitmapSource.Create` が配列をコピーする）。大きな画像では一時的にメモリが倍になる。
