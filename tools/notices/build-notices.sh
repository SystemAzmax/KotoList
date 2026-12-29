#!/usr/bin/env bash
#
# ThirdPartyNotices.txt を、NuGet パッケージ付属のライセンスファイルなどから作成する。
# NuGet パッケージや .NET のランタイムを更新したら、下のバージョンを書き換えてから実行する
# （詳しくは docs/BuildGuide.md の「ライセンス表示の更新」を参照）。
#
# 使い方（Git Bash で、リポジトリのフォルダーから実行する）:
#   bash tools/notices/build-notices.sh [出力先] [ライセンスファイルのフォルダー]
# 出力先の既定は src/KotoList.WinUI/ThirdPartyNotices.txt。
# ライセンスファイルのフォルダーの既定は tools/notices/licenses
# （パッケージにライセンスファイルが無いソフトウェアの LICENSE を、パッケージを作ったコミットから取って置いている）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
# アプリのプロジェクトのフォルダー（リポジトリのフォルダーからの相対パス）
APP_DIR="src/KotoList.WinUI"
OUT="${1:-$SCRIPT_DIR/../../$APP_DIR/ThirdPartyNotices.txt}"
DL="${2:-$SCRIPT_DIR/licenses}"
P="$(cygpath -u "$USERPROFILE")/.nuget/packages"

# 改行を LF にそろえ、先頭の BOM を消し、末尾に改行を付けて出力する
emit_file() {
  tr -d '\r' < "$1" | sed '1s/^\xEF\xBB\xBF//'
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
ことリスト サードパーティ ソフトウェアのライセンス情報
================================================================================

ことリストは、次のソフトウェアを使用しています。
各ソフトウェアの著作権表示とライセンスを、原文のまま記載します。

  1. .NET Community Toolkit (CommunityToolkit.Mvvm 8.4.2) - MIT License
  2. Entity Framework Core、Microsoft.Data.Sqlite 10.0.16 - MIT License
  3. SQLitePCLRaw 2.1.14 - Apache License 2.0
  4. SQLite - Public Domain
  5. .NET 10（.NET ランタイム 10.0.16、Microsoft.Extensions のライブラリ 10.0.16・11.0.1）- MIT License
  6. Microsoft Graph SDK for .NET (Microsoft.Graph 6.12.0、Microsoft.Graph.Core 4.0.1) - MIT License
  7. Kiota のライブラリ (Microsoft.Kiota.* 2.0.0) - MIT License
  8. Std.UriTemplate 2.0.8 - Apache License 2.0
  9. Azure.Core 1.50.0 - MIT License
 10. Microsoft Authentication Library for .NET
     (Microsoft.Identity.Client、Microsoft.Identity.Client.Broker 4.93.0) - MIT License
 11. MSAL ランタイム (Microsoft.Identity.Client.NativeInterop 0.20.7)
     - Microsoft ソフトウェア ライセンス条項
 12. Microsoft.IdentityModel 8.18.0 - MIT License
 13. Microsoft.IO.RecyclableMemoryStream 3.0.1 - MIT License
 14. Microsoft Edge WebView2 SDK 1.0.3719.77 - BSD 3-Clause 形式のライセンス
 15. Windows App SDK 2.7.2（WinUI などの部品）- Microsoft ソフトウェア ライセンス条項
 16. Windows SDK の .NET 向けプロジェクション (Microsoft.Windows.SDK.NET.Ref 10.0.19041.87)
     - Microsoft ソフトウェア ライセンス条項
 17. MCP C# SDK (ModelContextProtocol、ModelContextProtocol.Core 2.5.0)
     - Apache License 2.0（一部は MIT License）
 18. Microsoft.Extensions.AI.Abstractions 11.1.0 - MIT License

付録として、.NET Community Toolkit、Microsoft Edge WebView2 SDK、.NET、
Windows App SDK に含まれるサードパーティのソフトウェアの表示を、
各ソフトウェアに付属のファイルから原文のまま記載します。

  付録 A. .NET Community Toolkit - ThirdPartyNotices.txt
  付録 B. Microsoft Edge WebView2 SDK - NOTICE.txt
  付録 C. .NET - THIRD-PARTY-NOTICES.TXT
  付録 D. Windows App SDK - NOTICE.txt
EOF

  section "1. .NET Community Toolkit (CommunityToolkit.Mvvm 8.4.2) - MIT License"
  emit_file "$P/communitytoolkit.mvvm/8.4.2/License.md"

  # EF Core と Microsoft.Data.Sqlite は同じリポジトリ（dotnet/efcore）のライセンス
  section "2. Entity Framework Core, Microsoft.Data.Sqlite 10.0.16 - MIT License"
  emit_file "$DL/efcore-LICENSE.txt"

  section "3. SQLitePCLRaw 2.1.14 - Apache License 2.0"
  printf 'Copyright 2014-2024 SourceGear, LLC\n'
  emit_file "$DL/sqlitepclraw-LICENSE.TXT"

  section "4. SQLite - Public Domain"
  cat <<'EOF'
SQLite is in the Public Domain.
https://www.sqlite.org/copyright.html
EOF

  # Microsoft.Extensions.*（AI を除く）と Microsoft.Bcl.AsyncInterfaces も、.NET のランタイムと同じリポジトリのもの。
  # Microsoft.Extensions の一部は、MCP C# SDK が求めるので 11.0.1 になる（ライセンスは同じ MIT）
  section "5. .NET 10 (.NET Runtime 10.0.16, Microsoft.Extensions libraries 10.0.16 and 11.0.1) - MIT License"
  emit_file "$P/microsoft.netcore.app.runtime.win-x64/10.0.16/LICENSE.TXT"

  section "6. Microsoft Graph SDK for .NET (Microsoft.Graph 6.12.0, Microsoft.Graph.Core 4.0.1) - MIT License"
  emit_file "$P/microsoft.graph/6.12.0/LICENSE.txt"

  section "7. Kiota libraries (Microsoft.Kiota.* 2.0.0) - MIT License"
  emit_file "$DL/kiota-dotnet-LICENSE.txt"

  section "8. Std.UriTemplate 2.0.8 - Apache License 2.0"
  emit_file "$DL/std-uritemplate-LICENSE.txt"

  section "9. Azure.Core 1.50.0 - MIT License"
  emit_file "$DL/azure-sdk-for-net-LICENSE.txt"

  section "10. Microsoft Authentication Library for .NET (Microsoft.Identity.Client, Microsoft.Identity.Client.Broker 4.93.0) - MIT License"
  emit_file "$DL/msal-dotnet-LICENSE.txt"

  section "11. MSAL Runtime (Microsoft.Identity.Client.NativeInterop 0.20.7) - Microsoft Software License Terms"
  emit_file "$P/microsoft.identity.client.nativeinterop/0.20.7/LICENSE"

  section "12. Microsoft.IdentityModel 8.18.0 - MIT License"
  emit_file "$DL/identitymodel-LICENSE.txt"

  section "13. Microsoft.IO.RecyclableMemoryStream 3.0.1 - MIT License"
  emit_file "$DL/recyclablememorystream-LICENSE.txt"

  section "14. Microsoft Edge WebView2 SDK 1.0.3719.77 - BSD 3-Clause style license"
  emit_file "$P/microsoft.web.webview2/1.0.3719.77/LICENSE.txt"

  section "15. Windows App SDK 2.7.2 - Microsoft Software License Terms"
  cat <<'EOF'
Copyright (c) Microsoft Corporation. All rights reserved.
Redistributed under the Microsoft Software License Terms for Microsoft Windows App SDK.
Third-party notices for the Windows App SDK are included in Appendix D.
EOF

  # 見出しのバージョンは、src/KotoList.WinUI/obj/project.assets.json の Microsoft.Windows.SDK.NET.Ref で確かめる
  section "16. Windows SDK .NET Projection (Microsoft.Windows.SDK.NET.Ref 10.0.19041.87) - Microsoft Software License Terms"
  cat <<'EOF'
Copyright (c) Microsoft Corporation. All rights reserved.
Redistributed under the Microsoft Software License Terms for the Windows SDK.
https://aka.ms/WinSDKLicenseURL
EOF

  # 著作権表示は、パッケージ（nuspec）の copyright
  section "17. MCP C# SDK (ModelContextProtocol, ModelContextProtocol.Core 2.5.0) - Apache License 2.0 (some parts under the MIT License)"
  printf '© Model Context Protocol a Series of LF Projects, LLC.\n\n'
  emit_file "$DL/mcp-csharp-sdk-LICENSE.txt"

  # Microsoft.Extensions.AI は、ほかの Microsoft.Extensions と違うリポジトリ（dotnet/extensions）のもの
  section "18. Microsoft.Extensions.AI.Abstractions 11.1.0 - MIT License"
  emit_file "$DL/dotnet-extensions-LICENSE.txt"

  section "付録 A. .NET Community Toolkit - ThirdPartyNotices.txt"
  emit_file "$P/communitytoolkit.mvvm/8.4.2/ThirdPartyNotices.txt"

  section "付録 B. Microsoft Edge WebView2 SDK - NOTICE.txt"
  emit_file "$P/microsoft.web.webview2/1.0.3719.77/NOTICE.txt"

  section "付録 C. .NET - THIRD-PARTY-NOTICES.TXT"
  emit_file "$P/microsoft.netcore.app.runtime.win-x64/10.0.16/THIRD-PARTY-NOTICES.TXT"

  section "付録 D. Windows App SDK - NOTICE.txt"
  # 部品のうち Base の NOTICE.txt が SDK 全体の表示（WinUI の NOTICE.txt の内容も含む）
  emit_file "$P/microsoft.windowsappsdk.base/2.7.2/NOTICE.txt"
} | sed 's/$/\r/' > "$OUT"  # Windows で開くファイルのため、改行を CRLF にして書き出す
