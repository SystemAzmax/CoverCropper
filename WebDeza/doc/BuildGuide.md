# webDeza のビルド方法

ビルド・テスト・配布用ビルドのコマンドは、リポジトリの [README](../../README.md) の「ビルドとテスト」を参照してください。
この文書には、リリースのときに手で直すところを書きます（StoreReleaseKit の決まりに従っています）。

## バージョンの上げ方

「このアプリについて」に表示するバージョンは、次の場所から読み取ります。
リリースのときは、ここを書き換えてください。

| | 読み取る場所 | 書き方の例 |
| --- | --- | --- |
| exe 版 | `WebDeza\WebDeza.csproj` の `<Version>` | `1.1.0` |

- 画面では、4 つ目の数字が 0 のときは省いて `1.1.0` のように表示します。
- webDeza には、まだストア版（パッケージ）がありません。
  ストア版を作るときは、`Package.appxmanifest` の `Identity` の `Version`（4 つ目の数字は必ず 0）を足し、
  2 か所を同じバージョンにそろえます。

## ライセンス表示の更新

［ヘルプ］→［ライセンス情報］で開く `WebDeza\ThirdPartyNotices.txt` は、
アプリと一緒に配布するソフトウェアのライセンスを、原文のまま並べたものです。
NuGet パッケージを追加・更新したときは、このファイルも更新してください。
webDeza の配布物は .NET のランタイムを含まない形（`--self-contained false`）なので、.NET と WPF のランタイムの節はありません。

ファイルは `tools\notices\build-notices.sh` で作ります。

1. スクリプトに書いてあるパッケージのバージョン（フォルダー名と、冒頭の一覧・各節の見出し）を、
   使っているバージョンに書き換えます。パッケージを追加したときは、節も追加します。
2. 一度ビルドして、NuGet のキャッシュにパッケージを取得しておきます。
3. Git Bash で、リポジトリのフォルダーから次を実行します。
   `WebDeza\ThirdPartyNotices.txt` が上書きされます。

   ```bash
   bash tools/notices/build-notices.sh
   ```

各節の取り出し元は次のとおりです。

- 各節の内容は、`%USERPROFILE%\.nuget\packages\<パッケージ名>\<バージョン>\` にある
  `License.md`、`ThirdPartyNotices.txt` などから取っています。
  今は CommunityToolkit.Mvvm の `License.md`（1 の節）と `ThirdPartyNotices.txt`（付録 A）だけです。
- 配布物に入る DLL は、配布用ビルドの出力フォルダー（CI の成果物 `webDeza-win-x64`）で確かめられます。
  `webDeza*.dll`・`WebDeza.*.dll` のほかの DLL は、どれもこのファイルに節が要ります。
- テストの `ThirdPartyNoticesTests` は、`WebDeza.csproj` の `PackageReference` のパッケージとバージョンが、
  このファイルに載っているかを確かめます。パッケージを更新してファイルを作り直し忘れると、テストが失敗します。
