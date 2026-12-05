# WebDeza.Mcp（webDeza の MCP サーバー）のコード説明

Claude Code などの MCP クライアントから、webDeza と同じ画像処理（開く・見る・フィルター・切り抜き・回転・反転・リサイズ・保存）を使うための、画面の無いコンソールアプリ（`webDeza.Mcp.exe`）。MCP クライアントが子プロセスとして起動し、標準入出力でやり取りする。

| 項目 | 内容 |
|---|---|
| 種類 | コンソールアプリ（`Exe`・`net10.0-windows`・x64）。アセンブリ名は `webDeza.Mcp` |
| 参照 | WebDeza.Core・WebDeza.Imaging・WebDeza.Modules |
| NuGet | `ModelContextProtocol`（MCP の C# SDK）・`Microsoft.Extensions.Hosting` |
| 設定・ログ | 設定なし。ログは標準エラー出力（警告以上） |
| 関連する設計書 | `WebDeza/doc/webDeza_設計書.md` の F-14・5.12、README の「webDeza MCP サーバー」 |

## 1. ファイル

| ファイル | 内容 |
|---|---|
| `Program.cs` | 起動（トップレベルステートメント）。ホストの組み立てと、ツールの登録 |
| `McpServerInfo.cs` | サーバー名（`webDeza`）と版（アセンブリの版） |
| `McpJson.cs` | 結果の JSON の設定（SDK の既定 + 日本語をエスケープしない） |
| `ToolErrorFilter.cs` | ツールのエラーを「理由の日本語の文だけ」にして返すフィルター |
| `ImagingCatalog.cs` | 形式とフィルターの登録（`ImagingModules.Register` を呼ぶ） |
| `ImageStore.cs` | 開いている画像の置き場（`ImageStore`・`StoredImage`）と、操作の直列化 |
| `Tools/CatalogTools.cs` | `list_formats`・`list_filters` |
| `Tools/ImageTools.cs` | `open_image`・`list_images`・`view_image`・`close_image`。結果の型 `ImageInfo`・引数の型 `ImageRegion` |
| `Tools/EditTools.cs` | `apply_filter`・`crop`・`transform`・`resize`・`undo`・`redo` |
| `Tools/SaveTools.cs` | `estimate_size`・`save_image` |
| `Tools/CatalogInfo.cs` | エンジンの記述（形式・フィルター・パラメーター）を MCP の結果の形にする。引数の値の検証（`ReadValues`） |

## 2. 起動（Program.cs）

```csharp
var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { Args = args });

// 標準出力は MCP の通信専用。ログはすべて標準エラー出力へ
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

builder.Services.AddSingleton(_ => new ImagingCatalog());
builder.Services.AddSingleton(s => new ImageStore(s.GetRequiredService<ImagingCatalog>().Formats));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services
    .AddMcpServer(o => o.ServerInfo = new() { Name = McpServerInfo.Name, Version = McpServerInfo.Version })
    .WithStdioServerTransport()
    .WithRequestFilters(f => f.AddCallToolFilter(ToolErrorFilter.Create))
    .WithTools<CatalogTools>(McpJson.Options)
    .WithTools<ImageTools>(McpJson.Options)
    .WithTools<EditTools>(McpJson.Options)
    .WithTools<SaveTools>(McpJson.Options);

await builder.Build().RunAsync();
```

- `CreateEmptyApplicationBuilder` を使い、既定の設定ファイル読み込みやコンソールへのログを入れない。**標準出力にログが 1 行でも混ざると、クライアントが通信を読めなくなる**ため。
- ツールのクラスは DI でコンストラクターに `ImageStore`・`ImagingCatalog`・`TimeProvider` を受け取る（primary constructor）。

## 3. ツールの書き方（MCP の C# SDK）

```csharp
[McpServerToolType]
public sealed class EditTools(ImageStore store, ImagingCatalog catalog)
{
    [McpServerTool(Name = "crop", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("開いている画像を、範囲の大きさに切り抜く（元に戻せる。元ファイルは変えない）。")]
    public Task<ImageInfo> Crop(
        [Description("画像の ID")] string imageId,
        [Description("切り抜く範囲（画像のピクセル座標）")] ImageRegion region,
        CancellationToken cancellationToken = default)
        => store.RunAsync(() => { ... }, EditFailedMessage, cancellationToken);
}
```

- `[McpServerToolType]` のクラスの `[McpServerTool]` のメソッドがツールになる。`Name` は snake_case。
- `[Description]` がツールと引数の説明として AI に渡る。**AI が正しく使えるかは、この説明の書き方で決まる**ので、範囲・既定値・関係するツールを書く。
- `ReadOnly`・`Destructive`・`Idempotent`・`OpenWorld` はツールの性質のヒント（annotations）。
- 戻り値の record は JSON（camelCase）にされて返る。画像を返すときは `CallToolResult` に `ImageContentBlock.FromBytes(png, "image/png")` と `TextContentBlock` を入れる（`view_image`）。
- 引数のオブジェクト（`ImageRegion`）は `required` プロパティ + `[Description]` で書くと、入力のスキーマになる。
- 自由なキーと値の引数は `IReadOnlyDictionary<string, JsonElement>` で受け、自分で型を確かめる（`CatalogInfo.ReadValues`）。

## 4. 画像の置き場: ImageStore

- 開いた画像は `StoredImage`（ID・元のパス・読んだ形式・`ImageHistory`・最後に保存した `StateId`）。ID は `img1`, `img2` … で、使い回さない。最大 50 枚。
- **操作は 1 つずつ順番に行う。** `SemaphoreSlim(1, 1)` で直列化し、`RunAsync(action, failureMessage, ct)` の中だけで画像に触れる。中で触っていないと `EnsureInside()` が `InvalidOperationException` を投げる（使い方の誤りを早く見つけるため）。
- `RunAsync` は、`McpException` と取り消し以外の例外を `McpException(日本語の文, 元の例外)` に包み直す。SDK はそれ以外の例外の文をクライアントに返さないため。メモリ不足は「メモリが不足しています」にする。
- 編集は `ImageHistory` に積むので、`undo`・`redo` は webDeza と同じ仕組み（50 段まで）。画像が変わらない編集（処理が入力をそのまま返した）は積まない（`EditTools.Commit` が `ReferenceEquals` で判定）。

## 5. エラーの返し方

```
ツールのメソッド ── McpException("日本語の理由") ──▶ ToolErrorFilter ──▶ { isError: true, content: [ "日本語の理由" ] }
```

- 引数の誤りは、画像を変えずに `McpException` を投げる。文は「何が悪いか + どうすればよいか」（例:「画像「img9」は開いていません。list_images で、開いている画像の ID を確かめてください。」）。
- `ToolErrorFilter` は、SDK が付ける英語の前置きとスタックトレースを避けるため、`McpException` を受けて文だけの結果にする。思いがけない例外（`InnerException` がある）だけ、警告として標準エラー出力に書く。
- メッセージの文は、webDeza の M01・M02・M07・M28 などと同じにしてある。
- **表示の言語**: MCP サーバーは言語の設定を持たず、Windows の表示言語に従う（webDeza 設計書 5.12・F-16）。フィルターと形式の名前・パラメーターの名前・読むのに要るもの・エンジンから来る例外の文（対応していない形式など）は、その言語（日本語でなければ英語）。ツールの説明と、このプロジェクトで書いた文（引数の誤りなど）は日本語のまま。

## 6. 引数の値の検証（CatalogInfo）

フィルターのパラメーターと形式のオプションは、エンジンの `ParameterDescriptor` から検証する。

- 記述に無いキー → エラー（使えるキーを文に入れる）
- 種類に合わない値（整数に小数・選択肢に無い・色として読めない）→ エラー
- 範囲外の数値 → 範囲に丸める（エラーにしない）。**使った値を結果に返す**（`ToDictionary`）
- 省略したキー → 既定値

`ParameterValues.Normalize` は合わない値を黙って既定値にするので、AI に誤りを伝えるため、その前に自分で確かめている。

## 7. 保存（SaveTools）

`estimate_size` と `save_image` は同じ `Encode` を通る（webDeza の `ExportService` と同じ流れ）。

1. `outputPath`（ファイル）か `outputFolder`（フォルダ。名前は `OutputFileNamer` で自動）のどちらか一方
2. 形式は `format` か、`outputPath` の拡張子から決める。拡張子が形式に合わなければエラー
3. 開いている画像の元ファイル・既にあるファイルにはエラー（上書きしない）
4. `ExportRenderer.Render` → `ExportEncoder.Encode`（`maxBytes` があれば品質を探す）
5. `SafeFileWriter.Write(path, encoded.Bytes, protectedPaths)`。**`estimate_size` で返したサイズと同じバイト列を書く**
6. `SavedStateId` を今の `StateId` にする（`hasUnsavedEdits` が false になる）

## 8. 新しいツールを足すとき

1. 近いクラス（`ImageTools`・`EditTools`・`SaveTools`）にメソッドを足すか、新しい `[McpServerToolType]` のクラスを作って `Program.cs` に `.WithTools<XxxTools>(McpJson.Options)` を足す
2. 画像に触るなら `store.RunAsync(...)` の中で行い、失敗時の文（`failureMessage`）を渡す
3. 引数の誤りは `McpException` で、日本語の「理由 + 直し方」にする
4. `WebDeza.Mcp.Tests` にテストを足す（ツールのクラスを直接 `new` して呼べる）
5. README のツールの表を更新する

フィルターや形式を足すだけなら、このプロジェクトは変えなくてよい（`ImagingModules` に登録すれば `list_filters` などに自動で出る）。
