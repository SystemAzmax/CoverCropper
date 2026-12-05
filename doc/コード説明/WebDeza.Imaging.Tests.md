# WebDeza.Imaging.Tests（エンジンと WIC プラグインの単体テスト）のコード説明

画像処理エンジン（WebDeza.Imaging）と標準の形式プラグイン（WebDeza.Imaging.Wic）の単体テスト。ソリューションでいちばんテストの数が多い。

| 項目 | 内容 |
|---|---|
| 種類 | xUnit のテスト（`net10.0-windows`・`UseWPF`） |
| 参照 | WebDeza.Imaging・WebDeza.Imaging.Wic |
| 実行 | `dotnet test WebDeza.Imaging.Tests` |
| 関連する設計書 | webDeza 設計書 6.1（テスト番号 E01〜） |

WPF を使うのは、WIC プラグインのテストと、PNG の基準ファイルを読む補助のためだけ（エンジンそのものは WPF に依存しない）。

## 1. ファイルの分け方

テストのファイルは、だいたい「対象のクラス名 + Tests」。

| 分類 | ファイル |
|---|---|
| 基本の型 | `ImageBufferTests`・`ValueTypeTests`（PixelRect・RgbColor・AspectRatio）・`ParameterValuesTests` |
| 基本操作 | `CropTests`・`ResizeTests`・`FlattenTests`・`PasteTests`・`OrientationTests`・`ImageOrientationTests` |
| フィルター | `XxxFilterTests`（1 フィルターに 1 ファイル。エッジ抽出とエンボス、グレイスケールとセピアは 1 ファイルにまとめてある）・`RegionFilterTests`・`FilterRegistryTests` |
| 形式 | `FormatRegistryTests` |
| 編集の補助 | `CropFrameRulesTests`・`CropFrameOperationsTests`・`SelectionRectTests`・`ImageHistoryTests`・`EditingModelTests`・`ExportRendererTests`・`ExportEncoderTests`・`SizeTargetSearchTests` |
| ファイル | `SafeFileWriterTests` |
| WIC プラグイン | `WicFormatsTests`・`WicDecoderTests`・`WicEncoderTests`・`BitmapSourceConverterTests` |

## 2. 補助クラス

| ファイル | 内容 |
|---|---|
| `TestBuffers.cs` | `Distinct(w, h)`（画素ごとに違う値の画像）・`DistinctOpaque`・`PixelAt(image, x, y)`・`AssertSameImage(expected, actual)` |
| `FakeFormats.cs` | `FakeFormat`・`FakeDecoder`（呼ばれた stream を覚え、`OnDecode` で例外などを差し込める）・`FakeEncoder`（品質 × 10 バイトを書く。オプションと画像を記録）・`TempFolder` |
| `WicTestHelper.cs` | WIC の形式を登録したレジストリ、WPF で画像を保存、レジストリでエンコード・デコード、透過のある画像・写真風の画像を作る |
| `WpfImageFiles.cs` | 基準ファイル（PNG）を `ImageBuffer` として読む |
| `TestCulture.cs` | `ModuleInitializer` で、テストの表示言語を `ja-JP` に固定する（フィルターの名前などをリソースから出すので、日本語で判定できるように） |
| `LocalizationTests.cs` | エンジンと WIC プラグインの文字列（webDeza 設計書 F-16）。そのスレッドだけ英語・日本語にしてフィルターと形式を作り、名前がその言語になること、言語で名前のほかが変わらないこと、resx のキーと `{0}` がそろっていることを確かめる |

偽物（Fake）を使うと、WIC に頼らずに `FormatRegistry` や `ExportEncoder` の決まり（例: サイズの上限の探索で、何回・どの品質でエンコードしたか）を確かめられる。

## 3. フィルターのテストの観点（InvertFilterTests の例）

新しいフィルターを足すときは、次の観点をそろえるとよい。

| テスト | 確かめること |
|---|---|
| `Descriptor_MatchesDesign` | Id・表示名・パラメーターの記述が設計書どおり |
| 計算のテスト | 代表的な色で、設計書の式どおりの値になる（アルファは変えない など） |
| `TwiceIsOriginal_AndInputDoesNotChange` | **入力の画像を変えない**（`ImageBuffer` の不変の約束） |
| `OpaqueImage_StaysOpaque` | `IsOpaque` が正しく引き継がれる |
| `IsIdentity_…` | 既定値で何もしない／するの判定 |
| `PixelScale_…` | 縮小プレビュー（PixelScale > 1）での扱い |
| `Canceled_Throws` | 取り消すと `OperationCanceledException` |

## 4. 基準ファイルとの一致（E07）

`ResizeTests` の `Apply_OpaqueImage_MatchesCoverCropperBaseline` は、CoverCropper.Tests の基準ファイル（`Baseline/expected/*.loaded.png` と `*.resized.png`）を読み、エンジンの `Resize` が載せ替える前の CoverCropper と同じ結果になることを確かめる。基準ファイルは複製せず、csproj でリンクして出力フォルダにコピーしている。

```xml
<None Include="..\CoverCropper.Tests\Baseline\expected\*.png"
      Link="Baseline\expected\%(Filename)%(Extension)"
      CopyToOutputDirectory="PreserveNewest" />
```

同じやり方で、CoverCropper のアイコン（10 サイズ入りの ICO）を ICO の読み込みのテストに使っている。

## 5. 参考になる書き方

- テストの中の `// E07` などのコメントは、設計書 6.1 のテスト番号。設計とテストの対応が追える。
- 計算のテストは「式を手で計算した期待値」を `[InlineData]` に並べる。丸めの境目（ちょうど 0.5）の例を入れる。
- 範囲の計算（`CropFrameCalculator`）のテストは、端・はみ出し・最小・比率ありなしを網羅する。純粋関数なので画面無しで速く回せる。
