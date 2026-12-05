# WebDeza.Imaging（画像処理エンジン）のコード説明

webDeza・CoverCropper・MCP サーバーが共用する画像処理エンジン。画像データの型、切り抜き・リサイズなどの基本操作、フィルター、形式（読み書き）の仕組み、保存の補助、元に戻す・やり直しの履歴を持つ。

| 項目 | 内容 |
|---|---|
| 種類 | クラスライブラリ（`net10.0`。`-windows` ではない） |
| 参照 | .NET の標準ライブラリだけ（WPF・WIC・WebDeza.Core を参照しない） |
| 参照される | WebDeza.Imaging.Wic・WebDeza.Modules・WebDeza・WebDeza.Mcp・CoverCropper |
| 関連する設計書 | `WebDeza/doc/webDeza_設計書.md` の 1.3・1.4・5.3・5.7・5.8・F-06 |

## 1. 設計の考え方

コードを読む前に押さえておくとよい約束ごと。

- **画像は不変。** `ImageBuffer` は作った後に中身を変えない。処理はすべて「入力を変えずに新しい `ImageBuffer` を返す」。何も変わらないとき（全体の切り抜き、同じ大きさへのリサイズ、既定値のフィルターなど）は、入力をそのまま返す。このおかげで、表示・履歴・プレビューが同じ配列を安心して共有できる。
- **画素の形式は 1 つだけ。** 8 bit の Bgra32（ストレートアルファ）。1 画素 4 バイト、stride は `Width * 4`。どんな形式のファイルも、読み込むときにこの形式へそろえる。
- **WPF に依存しない。** WIC（`System.Windows.Media.Imaging`）を使う部分は、別のプロジェクト（WebDeza.Imaging.Wic）に切り出してある。エンジンはインターフェース（`IImageFormat` など）だけを知る。
- **元画像を変えない仕組みを 2 か所に閉じ込める。** 元ファイルを開くのは `FormatRegistry` だけ（読み取り専用で開く）、ファイルを書くのは `SafeFileWriter` だけ（既存のファイルと元画像のパスには書かない）。設計書 1.4。
- **登録で増やす。** 形式は `FormatRegistry`、フィルターは `FilterRegistry` に登録する。画面の入力欄は、登録された `ParameterDescriptor` から自動で作られる。
- **取り消しできる。** 時間のかかる処理は `CancellationToken` を受け取り、`Parallel.For` の `ParallelOptions` に渡す。
- **丸めは決まった方法で。** 0.5 は 0 から遠い方へ（`MidpointRounding.AwayFromZero`）。ちょうど 0.5 の所で結果がぶれないよう、多くのフィルターは整数（1000 倍・100 倍した値）で計算する。

## 2. フォルダとファイル

| パス | 内容 |
|---|---|
| `ImageBuffer.cs` | 画像の型（Bgra32・不変） |
| `PixelRect.cs` / `RgbColor.cs` / `AspectRatio.cs` | 矩形・色・縦横比の値型（`record struct`） |
| `ImageTooLargeException.cs` | 幅 × 高さ × 4 が配列の上限を超えるときの例外 |
| `Operations/` | 基本操作: `Crop`・`Resize`・`Flatten`・`Paste` |
| `Geometry/` | 向き: `ImageOrientation`（回転・反転の組み合わせ）・`Orientation`（画像に適用） |
| `Filters/` | フィルターの仕組み（`IImageFilter`・`FilterRegistry`・`RegionFilter`）と標準フィルター 16 個 |
| `Parameters/` | パラメーターの記述（`ParameterDescriptor`）と値（`ParameterValues`）。フィルターと形式のオプションで共用 |
| `Formats/` | 形式の仕組み: `IImageFormat`・`IImageDecoder`・`IImageEncoder`・`FormatRegistry` など |
| `Editing/` | 編集の補助: 選択範囲の計算・履歴・保存（エンコード）・ファイルサイズの上限の探索 |
| `IO/SafeFileWriter.cs` | ファイルを安全に書く唯一の場所 |
| `Resources/Strings.resx`・`Strings.ja.resx` | 利用者に見える文字列（フィルターの名前・パラメーターの名前と選択肢・利用者に見える例外の文）。英語が既定の言語で、日本語はサテライト。クラス `WebDeza.Imaging.Resources.Strings` は internal（webDeza 設計書 F-16） |

## 3. 基本の型

### ImageBuffer

```csharp
public sealed class ImageBuffer
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }   // B, G, R, A, B, G, R, A, ...
    public bool IsOpaque { get; }   // すべてのアルファが 255 か
    public static ImageBuffer Create(int width, int height, byte[] pixels, bool? isOpaque = null);
    public static int GetByteLength(int width, int height);
}
```

- `Create` は配列を**複製しない**。渡した後に配列を書き換えてはいけない。
- `isOpaque` を渡さない（`null`）と、全画素のアルファを調べて決める。分かっているときは渡すと速い（例: `Crop` は「不透明な画像の一部は不透明」なので `true` を渡す）。
- `GetByteLength` は配列を確保する前の検証に使う。画素数が `Array.MaxLength / 4` を超えると `ImageTooLargeException`。

### 値型

| 型 | 内容 |
|---|---|
| `PixelRect(X, Y, Width, Height)` | 画像のピクセル座標の矩形 |
| `RgbColor(R, G, B)` | 不透明な色（背景色など） |
| `AspectRatio(width, height)` | 縦横比。約分して持つので `1024:768 == 4:3`。`default`（0:0）は「比率なし」 |

## 4. 基本操作（Operations）

どれも `static` メソッド `Apply(...)` を 1 つ持つ。入力は変えない。

| クラス | すること | 補足 |
|---|---|---|
| `Crop.Apply(image, rect)` | 矩形を切り出す | はみ出すと `ArgumentOutOfRangeException`。`X + Width` は `long` で比べる（int のあふれ対策） |
| `Resize.Apply(image, w, h)` | Lanczos3 でリサイズ | 縮小時はカーネルを広げる。透過のある画像は乗算済みアルファで計算（透明部分の色がにじまない）。**不透明な画像の計算は CoverCropper の旧 `ImageResizer` と完全一致させてある**（テスト E07 で基準ファイルと比べる。変えるときは要注意） |
| `Flatten.Apply(image, background)` | 背景色の上に重ねて不透明にする | `(色 × a + 背景 × (255 − a) + 127) / 255`。透過を保てない形式で保存するときに使う |
| `Paste.Apply(image, patch, x, y)` | 一部を patch の画素で置き換える | 合成はしない（アルファごと写す）。範囲へのフィルターと、履歴の元に戻すで使う |

実装の型（参考になる書き方）:

- 行ごとに `Parallel.For(0, height, new ParallelOptions { CancellationToken = ct }, y => { ... })` で並列化する。
- 画素の並べ替えだけのときは `MemoryMarshal.Cast<byte, uint>` で 1 画素を `uint` 1 個として扱う（`Orientation`・`InvertFilter`）。
- 縦の計算でスレッドごとの作業用配列が要るときは、`Parallel.For` の localInit 付きのオーバーロードを使う（`Resize`）。

## 5. 向き（Geometry）

- `ImageOrientation(rotation, flipHorizontal)` は「左右反転 → 時計回りに回転」の組み合わせ（8 通り）。EXIF Orientation の 1〜8 と 1 対 1 に対応し、`ToExif()` / `FromExif()` で変換できる。
- `RotateRight()`・`RotateLeft()`・`FlipHorizontally()`・`FlipVertically()` は、今の向きに見た目どおりの操作を足した向きを返す。
- `Orientation.Apply(image, orientation)` / `ApplyExif(image, exif)` が画素を実際に並べ替える。出力の 1 行が「入力の画素を start から step ずつ読んだもの」になることを利用して、番号ごとに `(start, step)` を決めている。

webDeza の回転・反転も、読み込み時の EXIF の反映も、このクラスで行う。

## 6. パラメーター（Parameters）

フィルターのパラメーターと、形式のオプション（JPEG の品質など）を同じ仕組みで扱う。画面の入力欄も MCP のツールの引数の検証も、ここから作る。

### ParameterDescriptor（記述）

```csharp
new ParameterDescriptor("radius", "半径", ParameterKind.Number, 0.0, Min: 0, Max: 100, Step: 0.5, Unit: "px")
```

| ParameterKind | 値の型 | 補足 |
|---|---|---|
| `Integer` | `long` | Min〜Max。四捨五入して範囲に丸める |
| `Number` | `double` | Min〜Max に丸める |
| `Boolean` | `bool` | |
| `Choice` | `string` | `Choices`（`ChoiceItem(Value, DisplayName)`）のどれか |
| `Color` | `string` | `"#RRGGBB"`（大文字にそろえる） |

- `Key` は設定ファイルなどに書かれるので、**一度決めたら変えない**。
- `Coerce(value)` は値を記述に合わせる。範囲外は丸め、型が違う・選択肢に無い・null は既定値にする。

### ParameterValues（値の集まり）

- キー → 値（`long`・`double`・`bool`・`string`）の**不変**の集まり。`With(key, value)` で 1 つ変えた新しいものを返す。
- `Normalize(descriptors)` で記述に合わせる（無いキーは既定値、範囲外は丸め、記述に無いキーは捨てる）。**フィルターは値を読む前に必ず `Normalize` する**（`RegionFilter` でも呼ぶ）。
- `Get<T>(key)` は `int`・`long`・`float`・`double` を相互に取り出せる（小数部のある実数を整数では取り出せない）。
- 数値は大きさで比べる（`85` と `85.0` は等しい）。JSON に書いて読み直したときに型が変わっても同じ値として扱うため。`GetHashCode` もそれに合わせてある。

## 7. フィルター（Filters）

### 仕組み

```csharp
public interface IImageFilter
{
    string Id { get; }                       // "blur" など。変えない
    string DisplayName { get; }              // メニュー・編集パネルに出す名前
    IReadOnlyList<ParameterDescriptor> Parameters { get; }
    bool IsIdentity(ParameterValues values); // 既定値で画像を変えないとき true
    ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context);
}
```

- `Apply` は入力を変えず、**大きさも変えない**（範囲にかけたとき元の位置へ貼り戻すため）。
- `FilterContext.PixelScale` は「この画像の 1 px がフル解像度の何 px か」。縮小した表示用画像でプレビューするとき 1 より大きくなる。半径・ブロックの大きさなど長さを持つフィルターは、長さを `PixelScale` で割って使い、プレビューと確定後の見た目をそろえる。確定・保存では `FilterContext.ForExport(ct)`（PixelScale = 1）。
- `Parameters` が空のフィルターは、webDeza では編集パネルを通さずメニューからすぐにかかる。
- `FilterRegistry` は登録順を保つ。登録順が編集パネル・MCP の一覧の並び順になる。

### RegionFilter（範囲にかける）

`RegionFilter.Apply(image, region, filter, values, context)` がフィルターを呼ぶ入口。

1. `region` があれば `Crop` で切り出す（範囲の誤りは値より先に検出）
2. 値を `Normalize` し、`IsIdentity` なら何もせず `image` を返す
3. フィルターをかけ、大きさが変わっていないことを確かめる
4. `region` があれば `Paste` で元の位置に貼る

範囲の外の画素はフィルターの材料にも入らない（ぼかしでも範囲外の色は混ざらない）。

### 標準フィルター

| クラス | Id | 表示名 | パラメーター |
|---|---|---|---|
| `BlurFilter` | `blur` | ぼかし | radius（実数 0〜100 px）。箱形ぼかし 3 回でガウスを近似、乗算済みアルファ |
| `MosaicFilter` | `mosaic` | モザイク | size（1〜200 px） |
| `InvertFilter` | `invert` | ネガポジ反転 | なし。`uint` の XOR で B・G・R を反転 |
| `GrayscaleFilter` | `grayscale` | グレイスケール | なし。Y = 299R + 587G + 114B（1000 倍の整数） |
| `SepiaFilter` | `sepia` | セピア調 | なし |
| `BrightnessContrastFilter` | `brightness-contrast` | 明度・コントラスト調整 | brightness・contrast（−100〜100）。LUT |
| `LevelsFilter` | `levels` | ガンマ・レベル補正 | black・white・gamma。LUT |
| `HueSaturationFilter` | `hue-saturation` | 色相・彩度調整 | hue（−180〜180）・saturation（−100〜100） |
| `SharpenFilter` | `sharpen` | シャープ | amount・radius・threshold。アンシャープマスク（中で `BlurFilter` を使う） |
| `EdgeDetectFilter` | `edges` | エッジ抽出 | なし。Y に Sobel |
| `EmbossFilter` | `emboss` | エンボス | なし |
| `DenoiseFilter` | `denoise` | ノイズ除去 | radius（0〜10）。メディアン（Huang の方法） |
| `ColorBlendFilter` | `color-blend` | カラー合成 | color・opacity |
| `RasterFilter` | `raster` | ラスタ効果 | period・amplitude・phase・margin（fill / wrap）・marginColor |
| `LineArtFilter` | `line-art` | CG原画調変換 | なし。エッジ抽出 → 反転 |
| `BrickFilter` | `brick` | レンガ模様 | width・height・bevel・offset。**既定値でも画像が変わる**（`IsIdentity` が常に false） |

共通部品（`internal`）:

- `ToneTable` — 256 段の表（LUT）で R・G・B を置き換える。`Build(v => ...)` で実数の関数から表を作り、1 回だけ丸める。明度・コントラスト、レベル補正が使う。
- `LumaKernel` — Y の 3×3 近傍から値を求める。`ILumaKernel` を実装した `struct` を型引数で渡す（インライン化させて速くする書き方）。エッジ抽出・エンボス・CG原画調が使う。

### フィルターの書き方（雛形）

`BrightnessContrastFilter` が短くて参考になる。

```csharp
public sealed class MyFilter : IImageFilter
{
    public const string FilterId = "my-filter";
    public const string AmountKey = "amount";

    // 値を確かめる（Normalize）のに使う記述。名前は使わない
    private static readonly ParameterDescriptor[] Descriptors = CreateDescriptors();

    // 名前はリソースから（Resources/Strings.resx と Strings.ja.resx の両方にキーを足す）
    private static ParameterDescriptor[] CreateDescriptors() =>
    [
        new(AmountKey, Strings.Filter_My_Amount, ParameterKind.Integer, 0, Min: 0, Max: 100, Unit: "%"),
    ];

    public string Id => FilterId;
    public string DisplayName { get; } = Strings.Filter_My;                         // 作ったときの表示言語
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } = CreateDescriptors(); // 同じ

    public bool IsIdentity(ParameterValues values) => Read(values) == 0;

    public ImageBuffer Apply(ImageBuffer source, ParameterValues values, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        context.CancellationToken.ThrowIfCancellationRequested();

        int amount = Read(values);
        if (amount == 0) return source;

        var dst = new byte[source.Pixels.Length];
        // Parallel.For で行ごとに計算する（ParallelOptions に CancellationToken を渡す）
        return ImageBuffer.Create(source.Width, source.Height, dst, source.IsOpaque);
    }

    // 値は必ず記述に合わせてから読む（無いキーは既定値、範囲外は丸め）
    private static int Read(ParameterValues values)
        => values.Normalize(Descriptors).Get<int>(AmountKey);
}
```

作ったら `WebDeza.Modules/ImagingModules.cs` に `filters.Register(new MyFilter());` を 1 行足す。webDeza のメニュー・編集パネルと MCP サーバーの `list_filters` に自動で出る（メニューの位置は `WebDeza/Views/FilterMenuLayout.cs` も確認）。テストは `WebDeza.Imaging.Tests` に `MyFilterTests.cs` を足す。

## 8. 形式（Formats）

### インターフェース

| 型 | 役割 |
|---|---|
| `IImageFormat` | 形式 1 つ。`Id`（`"jpeg"` など。変えない）・`DisplayName`・`Extensions`（先頭が保存時の拡張子）・`Capabilities`・`Requirement`・`Decoder`・`Encoder` |
| `FormatCapabilities` | `[Flags]`: `Decode`・`Encode`・`Alpha`（透過を保てる） |
| `IImageDecoder` | `Decode(stream, ct)` → `DecodedImage`（向きを直した Bgra32）、`DecodeThumbnail(stream, maxSize, ct)` |
| `IImageEncoder` | `Options`（オプションの記述）・`SizeTuning`・`Encode(image, options, output, ct)` |
| `SizeTuning(ParameterKey)` | 「この整数オプションを上げるとファイルが大きくなる」という宣言（JPEG の quality）。これがある形式だけファイルサイズの上限を指定できる |
| `DecodedImage(Image, FormatId, Metadata)` / `ImageMetadata(AppliedExifOrientation, FrameCount)` | 読み込み結果 |
| `UnsupportedImageFormatException` | 読めない形式。`NotSupportedException` の派生。`Requirement`（例:「HEIF 画像拡張機能」）が入っていればメッセージ M21 に使う |

エンコーダーの約束: メタデータは書かない。同じ画像・同じオプションなら毎回同じバイト列になる（保存サイズの表示と実際のファイルサイズを一致させるため）。

### FormatRegistry

- `Register(format)` — Id・拡張子の重複、記述の誤り（拡張子が `.` で始まらない、Decode なのに Decoder が無い等）を例外にする。
- `FindById` / `FindByExtension` / `CanDecode(path)` / `Decodable` / `Encodable`。
- `Decode(path)` / `DecodeThumbnail(path, maxSize)` — 元ファイルを `FileMode.Open, FileAccess.Read, FileShare.Read` で開き、読み終えたらすぐ閉じる。**元ファイルを開くのはここだけ。**

## 9. 編集の補助（Editing）

### 選択範囲の計算: CropFrameCalculator・FrameRules・FrameHandle

すべて純粋関数（static・副作用なし）で、テストしやすい。座標は画像のピクセル座標（整数）。

| メソッド | 用途 |
|---|---|
| `Rules(w, h, aspect, minLength)` | 画像の大きさと比率から `FrameRules`（最小・最大の大きさ）を作る |
| `Initial(rules)` | 最大の矩形を中央に置く（すべて選択・比率を変えたとき） |
| `Clamp(rect, rules)` | 大きさと位置を規則に収める |
| `Center` / `Move(rect, dx, dy, rules)` | 中央に置く / px 単位で動かす（矢印キー） |
| `FromDrag(sx, sy, ex, ey, rules)` | ドラッグで新しく作る |
| `ResizeFromHandle(rect, handle, px, py, rules)` | 8 つのハンドルのドラッグで大きさを変える |
| `ResizeAroundCenter(rect, newWidth, rules)` | 中心を保って幅を変える（＋/－ キー） |
| `FitToAspect(rect, rules)` | 比率を変えたときに、中心と面積をなるべく保って合わせ直す |
| `Mirror(rect, horizontal, rules)` | 画像を反転したときに枠の位置も移す |

`FrameRules.HeightForWidth(width)` は比率があるときに幅から高さを求める（整数演算の四捨五入）。

### 履歴: ImageHistory

- 画像 1 枚ごとに 1 つ。`Push(name, next, changedRegion)` で確定した編集を積み、`Undo()` / `Redo()` で戻る。
- `changedRegion` を渡すと（範囲へのフィルター）、範囲の前後の画素だけを持つ。それ以外（切り抜き・回転）は前後の画像全体を持つ。
- 上限は 50 段・512 MB（同じ配列は 1 回だけ数える）。超えたら古い段から捨てる。
- `StateId` は状態ごとの番号。「保存した時点の状態か」の判定に使う。
- UI スレッド専用（スレッドセーフではない）。

### 保存: ExportSettings・ExportRenderer・ExportEncoder・SizeTargetSearch

保存の流れ（webDeza の保存ダイアログ・一括保存、MCP の `save_image` が同じ流れを使う）:

```
今の画像 ─▶ ExportRenderer.Render   … 透過を保てない形式なら背景色で Flatten
          ─▶ ExportEncoder.Encode    … メモリ上でエンコード（ファイルには書かない）
               └ 上限あり & SizeTuning あり → SizeTargetSearch.FindLargest で品質を二分探索
          ─▶ EncodedImage.Bytes      … このバイト列をそのまま SafeFileWriter で書く
```

- `ExportSettings(FormatId, FormatOptions, SizeLimitBytes, Background)` は不変の record。`FormatOptions` は「形式 Id → オプション」で、形式を切り替えても形式ごとの値を覚えておける。比較は中身で行う（保存サイズの計算結果を使い回すかの判定に使う）。
- `EncodedImage.FitsSizeLimit` が false のときは、品質を最低にしても上限を超えた（メッセージ M26）。
- `SizeTargetSearch.FindLargest` は、まず最大値を試し、収まらなければ二分探索する（1〜100 なら 8 回以内）。結果は必ず上限以下（単調でない場合も上限は守る）。
- 「表示したサイズ = 保存したファイルのサイズ」を保証するため、保存時はエンコードし直さず `Bytes` をそのまま書く。

`ParameterValuesMap`（internal）は「Id → ParameterValues」の辞書を凍結（`FrozenDictionary`）・比較する補助。

## 10. ファイルを書く: SafeFileWriter

```csharp
SafeFileWriter.Write(path, bytes, protectedPaths);          // バイト列を書く
SafeFileWriter.Write(path, stream => { ... }, protectedPaths); // Stream に書く
```

1. パスが `protectedPaths`（元画像）と同じなら `InvalidOperationException`（大文字小文字は区別しない）
2. 既にファイルかフォルダがあれば `IOException`（上書きしない）
3. 同じフォルダの一時ファイル `.{名前}_{GUID}.tmp` に `FileMode.CreateNew` で書き、`Flush(flushToDisk: true)`
4. `File.Move(temp, path, overwrite: false)` でリネーム。失敗したら一時ファイルを消して例外を投げ直す

## 11. 拡張・変更するときの注意

- **`Resize` の不透明画像の計算を変えない。** CoverCropper の出力が変わる。変えるなら基準ファイルとの一致テスト（E07・`BaselineRegressionTests`）を確認する。
- **`Id` と `Key` を変えない。** 設定ファイル（webDeza の `settings.json`）や MCP の引数に書かれている。
- **利用者に見える文字はリソースに書く。** フィルターの名前・パラメーターの名前・選択肢は、`Resources/Strings.resx`（英語）と `Strings.ja.resx`（日本語）の両方に足す。`DisplayName` と `Parameters` は、フィルターを作ったとき（登録するとき）の表示言語の値を持つ（`LocalizationTests` が、英語と日本語で作って確かめる）。プログラムの誤りで出る例外の文は日本語のままでよい（webDeza 設計書 F-16）。
- **エンコーダーは決定的に。** 同じ入力で同じバイト列を返さないと、保存サイズの表示がずれる。
- **新しい処理も「入力を変えない」を守る。** `source.Pixels` に書き込むと、履歴やプレビューが壊れる。
- **大きい画像に注意。** 中間の配列が `Array.MaxLength` を超えないか（`Resize` は事前に確かめている）、`(long)` で掛け算しているか。
