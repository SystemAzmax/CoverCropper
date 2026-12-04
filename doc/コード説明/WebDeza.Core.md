# WebDeza.Core（アプリ共通の部品）のコード説明

webDeza・CoverCropper・MCP サーバーで共通に使う、画像処理以外の小さな部品。データフォルダの場所、ログ、JSON の設定ファイル、出力ファイル名、ファイルサイズの表示を持つ。

| 項目 | 内容 |
|---|---|
| 種類 | クラスライブラリ（`net10.0`） |
| 参照 | .NET の標準ライブラリだけ |
| 参照される | WebDeza・CoverCropper・WebDeza.Mcp |
| テスト | `WebDeza.Tests/Core/` |

## 1. クラス一覧

| クラス | 内容 |
|---|---|
| `AppPaths`（static） | `%APPDATA%\{アプリ名}` の組み立て。`GetDataFolder`・`GetLogFile`（`logs\app.log`）・`GetSettingsFile`（`settings.json`） |
| `AppLog` | ファイルへの簡易ログ |
| `JsonSettingsService<T>` | JSON の設定ファイルの読み書き |
| `OutputFileNamer` | 出力ファイル名 `元名_yyyyMMdd_HHmmss.拡張子` を作る |
| `FileSizeFormatter`（static） | バイト数を「182.4 KB」などの文字にする |

## 2. 各クラスのポイント

### AppPaths

アプリ名を引数に取るので、webDeza は `"webDeza"`、CoverCropper は `"CoverCropper"` を渡し、別々のフォルダを使う（互いの設定を読み書きしない）。

### AppLog

```csharp
var log = new AppLog(AppPaths.GetLogFile("webDeza"));
log.Write("起動");
log.Error("画像を開けませんでした", ex);   // [ERROR] 状況 + 改行 + 例外の内容
```

- 1 件は `yyyy-MM-dd HH:mm:ss.fff メッセージ` の形で末尾に足す。
- `Lock`（.NET 9 以降の `System.Threading.Lock`）で排他する。
- 書けなくても例外を投げない（ログの失敗でアプリを止めない）。
- 時刻は `TimeProvider` で受け取る（テストで差し替えるため）。

### JsonSettingsService\<T\>

```csharp
var service = new JsonSettingsService<AppSettings>(AppPaths.GetSettingsFile("webDeza"));
var settings = service.Load();     // 無い・壊れている → new T()
if (service.LastLoadError is { } error) { /* 壊れていたことを知らせる */ }
service.Save(settings);
```

- `Load` は例外を投げない。ファイルが無ければ既定値（`LastLoadError` は null）、壊れていれば既定値を返して `LastLoadError` に理由を入れる。
- `Save` は `{パス}.tmp` に書いてから `File.Move(..., overwrite: true)` で置き換える。途中で失敗しても壊れた設定ファイルが残らない。
- JSON の書き方（`JsonSerializerOptions`）は差し替えられる。webDeza はここに `ParameterValues` 用のコンバーターを足して渡している（`WebDeza/Services/ParameterValuesJsonConverter.cs`）。

### OutputFileNamer

```csharp
var path = new OutputFileNamer().CreatePath(outputFolder, sourcePath, DateTime.Now, ".jpg");
// D:\out\photo_20261204_153000.jpg（あれば _2, _3 …）
```

- 既に使われているパス（ファイルでもフォルダでも）なら `_2`, `_3` … を付ける。
- 「使われているか」の判定（`Func<string, bool>`）はコンストラクターで差し替えられる（テスト用）。
- ここで重複を避けても、書くまでの間に別のファイルができる可能性はある。最終的な「上書きしない」は `SafeFileWriter`（WebDeza.Imaging）が保証する。

### FileSizeFormatter

1 KB = 1024 バイト。`1023 B` / `1.0 KB` / `182.4 KB` / `1.46 MB`。丸めると 1024.0 KB になる大きさは MB で出す。

## 3. 参考になる書き方

- **テストのための差し替え口をコンストラクターに用意する**（`TimeProvider`・`Func<string, bool>`）。インターフェースを作るほどでもない小さな依存には、デリゲートで十分。
- **ArgumentException.ThrowIfNullOrEmpty などのガード節**を各メソッドの先頭に置く。リポジトリ全体で同じ書き方。
- **例外は `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)` のように絞る。** 想定外の例外は握りつぶさない。
