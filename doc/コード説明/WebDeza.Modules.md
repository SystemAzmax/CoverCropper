# WebDeza.Modules（形式とフィルターの登録）のコード説明

形式とフィルターを登録する 1 か所。webDeza と MCP サーバーが同じ登録を使うために、独立したプロジェクトにしてある。

| 項目 | 内容 |
|---|---|
| 種類 | クラスライブラリ（`net10.0-windows`） |
| 参照 | WebDeza.Imaging・WebDeza.Imaging.Wic |
| 参照される | WebDeza（`Composition/AppModules.cs` から呼ぶ）・WebDeza.Mcp（`ImagingCatalog` から呼ぶ） |
| 関連する設計書 | `WebDeza/doc/webDeza_設計書.md` の 1.3・5.12 |

## 1. 中身

ファイルは `ImagingModules.cs` の 1 つだけ。

```csharp
public static class ImagingModules
{
    public static void Register(FormatRegistry formats, FilterRegistry filters)
    {
        formats.AddWicFormats();              // 標準の 10 形式
        filters.Register(new BlurFilter());   // 登録順 = 編集パネル・list_filters の並び順
        filters.Register(new MosaicFilter());
        // … 標準フィルター 16 個
    }
}
```

## 2. 使われ方

```
WebDeza  ─ Composition/AppModules.cs ─┐
                                      ├─▶ ImagingModules.Register(formats, filters)
WebDeza.Mcp ─ ImagingCatalog.cs ──────┘
```

- 道具（キャンバスの「選択」「手のひら」）は画面だけのものなので、ここではなく `WebDeza/Composition/AppModules.cs` で登録する。
- CoverCropper はこの登録を使わない（JPEG 固定の簡易版なので、必要な形式とエンコーダーを自分で使う）。

## 3. 形式・フィルターを足すとき

1. フィルターなら `WebDeza.Imaging/Filters/` に `IImageFilter` の実装を作る（雛形は [WebDeza.Imaging.md](WebDeza.Imaging.md) の 7 章）
2. ここに `filters.Register(new XxxFilter());` を 1 行足す（並べたい位置に）
3. webDeza のメニュー［フィルター］の位置を決める（`WebDeza/Views/FilterMenuLayout.cs`。[WebDeza.md](WebDeza.md) 参照）
4. テストを足す（`WebDeza.Imaging.Tests`）。MCP の `list_filters` にも自動で出る

形式を足すときも同じで、`IImageFormat` の実装を作り、`formats.Register(...)` を足す。
