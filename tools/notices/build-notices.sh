#!/usr/bin/env bash
#
# webDeza の ThirdPartyNotices.txt を、NuGet パッケージ付属のライセンスファイルなどから作成する。
# NuGet パッケージを更新したら、下のバージョンを書き換えてから実行する
# （詳しくは WebDeza/doc/BuildGuide.md の「ライセンス表示の更新」を参照）。
#
# webDeza の配布物（dotnet publish の --self-contained false。.NET と WPF のランタイムは入らない）に入る
# サードパーティのソフトウェアは CommunityToolkit.Mvvm だけなので、その節と付録だけを置く。
#
# 使い方（Git Bash で、リポジトリのフォルダーから実行する）:
#   bash tools/notices/build-notices.sh [出力先] [ライセンスファイルのフォルダー]
# 出力先の既定は WebDeza/ThirdPartyNotices.txt。
# ライセンスファイルのフォルダーの既定は tools/notices/licenses
# （パッケージにライセンスファイルが無いソフトウェアの LICENSE を置く。今は無い）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
# アプリのプロジェクトのフォルダー（リポジトリのフォルダーからの相対パス）
APP_DIR="WebDeza"
OUT="${1:-$SCRIPT_DIR/../../$APP_DIR/ThirdPartyNotices.txt}"
DL="${2:-$SCRIPT_DIR/licenses}"
P="$(cygpath -u "$USERPROFILE")/.nuget/packages"

# 改行を LF にそろえ、末尾に改行を付けて出力する
emit_file() {
  tr -d '\r' < "$1"
  printf '\n'
}

section() {
  printf '\n\n================================================================================\n'
  printf '%s\n' "$1"
  printf '================================================================================\n\n'
}

{
  printf '\xEF\xBB\xBF'
  cat <<'EOF'
webDeza サードパーティ ソフトウェアのライセンス情報
================================================================================

webDeza は、次のソフトウェアを使用しています。
各ソフトウェアの著作権表示とライセンスを、原文のまま記載します。

  1. .NET Community Toolkit (CommunityToolkit.Mvvm 8.4.2) - MIT License

付録として、.NET Community Toolkit に含まれるサードパーティのソフトウェアの表示を、
付属のファイルから原文のまま記載します。

  付録 A. .NET Community Toolkit - ThirdPartyNotices.txt
EOF

  section "1. .NET Community Toolkit (CommunityToolkit.Mvvm 8.4.2) - MIT License"
  emit_file "$P/communitytoolkit.mvvm/8.4.2/License.md"

  section "付録 A. .NET Community Toolkit - ThirdPartyNotices.txt"
  emit_file "$P/communitytoolkit.mvvm/8.4.2/ThirdPartyNotices.txt"
} | sed 's/$/\r/' > "$OUT"  # Windows で開くファイルのため、改行を CRLF にして書き出す
