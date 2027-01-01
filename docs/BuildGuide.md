# ビルド手順

## 必要なもの

- .NET 10 SDK 以降（`global.json` で 10.0.100 以降の SDK を使う）
- Visual Studio 2026（「WinUI アプリケーション開発」ワークロード）

## ビルドと実行

- Visual Studio で `KotoList.slnx` を開き、スタートアップ プロジェクトを `KotoList.WinUI`、
  プラットフォームを `x64` などにして実行する（MSIX パッケージとして配置される）
- コマンドラインでのビルド:

```
dotnet build src/KotoList.WinUI -p:Platform=x64
```

アプリはパッケージ版としてだけ動かす（データの保存先に `ApplicationData.Current.LocalFolder` を使うため）。

- Visual Studio でリビルドした直後のデバッグの開始で、「The project needs to be deployed before we can debug」と出て止まることがある。
  出力ウィンドウ（配置）には `DEP1000: ファイル "…\resources.pri" をレイアウト "…\AppX\resources.pri" にコピーできません。… ユーザー マップ セクションで開いたファイル [0x800704C8]` が出ている。
  パッケージの登録が変わったときに、スタートメニューなどが表示名（`ms-resource:AppDisplayName`）を読むために resources.pri を開いていて、上書きできないためと考えられる。
  もう一度デバッグを開始すれば動く。リビルドではなくビルドを使うと起きにくい

### ストア版と開発版を同じ PC で使う

Debug ビルドは、ストア版とは別のアプリ「ことリスト (開発版)」（英語の環境では「KotoList (Dev)」）として登録される。
ストア版を入れたままデバッグでき、データのフォルダーも分かれるので、デバッグでストア版のデータが変わることはない。

- csproj で、Debug のときだけ `Package.appxmanifest` の代わりに `Package.Debug.appxmanifest` を使う。
  Release（ストアに出すパッケージ）は `Package.appxmanifest` を使う
- `Package.Debug.appxmanifest` と `Package.appxmanifest` の違いは、次の 4 つだけにする。
  それ以外は同じであることを、テスト（`AppInfoFilesTests`）で確かめている。`Package.appxmanifest` を変えたら、Debug 用も同じように変える
  - `Identity` の `Name`：末尾に `.Dev` を付ける（`F0C48714.KotoList.Dev`）
  - 表示名：`ms-resource:AppDisplayNameDev`（`Strings\<言語>\Resources.resw` の `AppDisplayNameDev`）
  - 通知から起動するための GUID（`ToastActivatorCLSID` と `com:Class` の `Id`）：ストア版と別の値にする。
    同じ値だと、開発版の通知を押したときにストア版が起動することがある
  - アプリ実行エイリアス：ストア版は `kotolist.exe`、開発版は `kotolist-dev.exe`（AI のアプリが MCP サーバーを起動するときの名前）
- 通知のボタンは、管理者の権限で動いているアプリでは使えない（Windows App SDK の制限。押すと、起動されたプロセスが落ちる）。
  Windows サンドボックスは UAC が無効で、アプリが管理者の権限で動く。サンドボックスで通知を確かめるときは、
  中で UAC を有効（`EnableLUA` を 1）にして起動し直し、ふつうの権限でアプリを動かす
- Release の構成でデバッグすると、ストア版と同じ名前で登録されるため、ストア版が置き換わる
- ストア版と同じ名前・同じバージョンの開発版が入っていると、ストアからのインストールが `0x80073CFB`
  （同じパッケージがすでにインストールされている）で失敗する。
  `Get-AppxPackage F0C48714.KotoList` で確かめ、`Remove-AppxPackage` で開発版を消してから、ストアで入れ直す

### MCP サーバーを開発版で試す

`KotoList.exe mcp` で、画面を出さない MCP サーバーとして動く（設計は `docs/ことリスト MCPサーバーの設計メモ.md`）。

1. Debug ビルドを Visual Studio で一度起動する（登録とデータベースの作成のため）
2. AI のアプリに登録する。Claude Code の例：`claude mcp add --scope user kotolist-dev -- kotolist-dev mcp`

- 読み書きするのは開発版のデータだけで、ストア版のデータは変わらない
- 書くツールは、開発版のデータをすぐに書き換える。元に戻す機能は無いので、残したいデータがあれば、先に設定の「エクスポート...」で書き出しておく
- 開発版にはストアのアドオンが無いので、書くツールは、はじめから使える。使えないときの動きは、PowerShell で次のコマンドを実行して切り替える（画面は出ない）。
  AI のアプリをつないだままでも、次の呼び出しから変わる。設定画面の表示は、設定を開き直すと変わる
  - `kotolist-dev ai-tools NotLicensed`：使えない
  - `kotolist-dev ai-tools Unknown`：確かめられない
  - `kotolist-dev ai-tools Licensed`：使える（設定の「AI 連携」の［購入...］を押しても、ストアは開かずにこの状態になる）
- 開発版の画面を開いたまま書くツールを使うと、画面にすぐ反映される
- ログは、データのフォルダーの `Logs\kotolist-mcp-<日付>.log`
- MCP サーバーが動いている間は、開発版を配置し直せない（使用中になる）。先に AI のアプリを終了する

## テスト

```
dotnet test
```

テストは Microsoft.Testing.Platform で動く（`global.json` の `test.runner`）。

## データベースのマイグレーション

スキーマ（`KotoList.Data.Local` のエンティティの設定）を変えたら、マイグレーションを追加する。
起動時に `LocalDatabaseInitializer` が自動で適用する（適用するものがあるときだけ）。

```
dotnet tool restore
dotnet ef migrations add <名前> --project src/KotoList.Data.Local --output-dir Migrations
```

## ストア版のパッケージ

`Package.appxmanifest` の Identity（Name / Publisher）は、Visual Studio の「パッケージ化と公開」→「アプリケーションをストアと関連付ける」で
Partner Center の値にしてある（手順は「[Partner Center での名前の予約](#partner-center-での名前の予約)」）。手で変えない。

- 関連付けでは `mp:PhoneIdentity` が `PhonePublisherId` 無しで追加されることがある。そのままだと、配置のときに
  「DEP0700: アプリケーションの登録に失敗しました。… 必要な属性 'PhonePublisherId' が見つかりません」で失敗するので、
  `PhonePublisherId="00000000-0000-0000-0000-000000000000"` を付ける（関連付けをやり直したときも確かめる）
- 関連付けでパッケージ名と発行元が変わると、Windows は別のアプリとして扱うため、前のパッケージのデータは見えなくなる。
  前のアプリで「エクスポート...」してから、新しいアプリで「インポート...」する
バージョンは「[バージョンの上げ方](#バージョンの上げ方)」を参照する。

ストアに出すパッケージを作るときの設定は、`KotoList.WinUI.csproj` に入れてある。

- `AppxAutoIncrementPackageRevision`: `False`（ビルドのたびにリビジョンを上げない。ストアはリビジョンが 0 である必要がある）
- `GenerateTestArtifacts`: `True`（サイドロード用のテスト パッケージも作る）
- `AppxBundlePlatforms`: `x86|x64|arm64`
- `AppxFilterOutUnusedLanguagesResourceFileMaps`: `False`（日本語のリソースのパッケージが除かれないように。下の「ストアに提出するパッケージの作り方」を参照）
- `PublishReadyToRunExclude`: `Microsoft.Graph.dll`（ReadyToRun にすると約 100 MB になり、パッケージの作成も遅くなるため）

Windows App SDK は、まとめパッケージ（`Microsoft.WindowsAppSDK`）ではなく、使う部品（`Foundation`、`WinUI`、`Runtime`）だけを参照している。
まとめパッケージを使うと、AI と ML の部品（`onnxruntime.dll`、`DirectML.dll`）も入り、パッケージが大きくなるため。
Windows App SDK を更新するときは、`Directory.Packages.props` の 3 つのバージョンを同じ値にそろえる。
アプリで新しい機能（ウィジェット、AI など）を使うときは、その部品のパッケージを足す。

### ストアに提出するパッケージの作り方

Visual Studio 付属の MSBuild で、x86 / x64 / arm64 をまとめたパッケージを作る（PowerShell、リポジトリのフォルダーから）。

```powershell
$msb = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\amd64\MSBuild.exe'
& $msb src\KotoList.WinUI\KotoList.WinUI.csproj /restore /m /p:Configuration=Release /p:Platform=x64 `
    /p:UapAppxPackageBuildMode=StoreUpload /p:AppxBundle=Always "/p:AppxBundlePlatforms=x86|x64|arm64" `
    "/p:AppxPackageDir=$PWD\artifacts\packages\" /p:GenerateAppxPackageOnBuild=true `
    /p:GenerateTemporaryStoreCertificate=false /p:AppxPackageSigningEnabled=true /p:PackageCertificateThumbprint=<拇印>
```

- 出来上がるもの（`artifacts\packages\`。Git の管理外）
  - `KotoList.WinUI_<バージョン>_x86_x64_arm64_bundle.msixupload`：Partner Center にアップロードするもの
  - `KotoList.WinUI_<バージョン>_Test\`：サイドロード用のテスト パッケージ（`<拇印>` の証明書で署名される）
- 作り直すときは、先に `src\KotoList.WinUI\bin\*\Release` と `obj\*\Release` を消す
- バンドルの中に、日本語のリソースのパッケージ（`KotoList.WinUI_<バージョン>_language-ja.msix`）があることを確かめる。
  ビルドツールの「使っていない言語のリソースを除く」処理が日本語まで除いてしまうため、
  csproj で `AppxFilterOutUnusedLanguagesResourceFileMaps` を `False` にしてある。これが無いと、日本語の環境でも英語で表示される
- `src\KotoList.Mcp` のような参照先のプロジェクトで、日本語の文字列を `～.ja.resx` に置かない。日本語だけの別の DLL（`ja\～.resources.dll`）になり、
  バンドルに入らず（日本語の環境でも英語になる）、arm64 のビルドも失敗する。`MessagesJa.resx` のように、文化の名前を付けずに本体の DLL に入れる
- `<拇印>` には、発行元（`Package.appxmanifest` の `Publisher`）と同じ名前の、コード署名用の証明書の拇印を指定する。
  `Get-ChildItem Cert:\CurrentUser\My | Where-Object Subject -eq '<Publisher の値>'` で探す
- ストアとの関連付けで csproj に足された `GenerateTemporaryStoreCertificate`（使い捨ての証明書でテスト パッケージに署名する設定）は、
  コマンドラインで 3 つのプラットフォームをまとめると、
  「`WinAppSdkRemoveDisposableSigningCertificate` タスクは、必要なパラメーター `CertificateThumbprint` に対して値を指定されていませんでした」
  で失敗する（Microsoft.Windows.SDK.BuildTools.MSIX 1.7.251221100）。そのため、上のコマンドでは使わずに、証明書を指定している

## アプリ名（日本語名と英語名）

アプリ名は、表示言語が日本語の場合は **ことリスト**、それ以外の言語では **KotoList**。
名前を変えるときは、次の 3 か所をそろえる。

| 表示される場所 | 名前を決めているところ | 言語の選び方 |
| --- | --- | --- |
| スタートメニュー、タスクバー、設定のアプリ一覧 | `src\KotoList.WinUI\Strings\<言語>\Resources.resw` の `AppDisplayName` | Windows の言語の設定。日本語が無い場合は、既定の言語（en-US）の名前 |
| ウィンドウのタイトル、「このアプリについて」 | `src\KotoList.Core\Services\AppDisplayName.cs` | 画面の文字列に使っている resw の `DisplayCulture`（ja-JP か en-US）。画面の言語と名前がずれないように、`CurrentUICulture` ではなくこれで選ぶ |
| 日本語の文章の中の名前（ライセンス表示など） | `AppDisplayName.JAPANESE` と、`tools\notices\build-notices.sh` | 常に日本語名 |

- `AppDisplayName.cs` の名前と resw の `AppDisplayName` が同じであることは、テスト（`AppInfoFilesTests`）で確かめている
- `Package.appxmanifest` の `DisplayName` と `Description` は、`ms-resource:AppDisplayName` のように
  リソースを参照している。マニフェストに名前を直接書かない
- パッケージの既定の言語（csproj の `DefaultLanguage`）は `en-US`。
  日本語と英語以外の言語では、既定の言語の名前（KotoList）が使われる
- データの保存先のフォルダー名やパッケージ名などの識別子は、英語名のまま変えない。
  変えると、既存のデータを読めなくなる

### Partner Center での名前の予約

パッケージに入れた名前は、言語ごとに Partner Center で予約済みの名前である必要がある。
予約していない名前があると、パッケージのアップロードでエラーになる。

1. Partner Center のアプリの **製品管理** → **アプリ名の管理** で、
   `ことリスト` と `KotoList` の両方を予約する
2. Visual Studio で `KotoList.WinUI` を右クリックし、
   **パッケージ化と公開** → **アプリケーションをストアと関連付ける** を選ぶ（予約を足したときは、やり直す）。
   `Package.StoreAssociation.xml` の予約済みの名前の一覧が更新される
   - 関連付けのあとに `Package.appxmanifest` の `DisplayName` が書き換わっていたら、
     `ms-resource:AppDisplayName` に戻す
3. 申請の **ストア登録情報** で、言語ごとの **製品名** を選ぶ（日本語はことリスト、英語は KotoList）

## バージョンの上げ方

「このアプリについて」に表示するバージョンは、`Package.appxmanifest` から読み取る。`Directory.Build.props` のバージョンは、exe のファイルの情報に入る。
リリースのときは、次の 2 か所を同じバージョンにそろえる。

| 書く場所 | 書き方の例 |
| --- | --- |
| `src\KotoList.WinUI\Package.appxmanifest` の `Identity` の `Version` | `1.2.0.0` |
| `Directory.Build.props` の `<Version>` | `1.2.0` |

- `src\KotoList.WinUI\Package.Debug.appxmanifest`（Debug ビルド用）の `Version` も同じ値にする（そろっていないとテストが失敗する）
- ストアに提出するパッケージは、4 つ目の数字（リビジョン）を 0 にする必要がある
- 画面では、4 つ目の数字が 0 のときは省いて `1.2.0` のように表示する

## リリースノート

バージョンごとの変更点は、[ReleaseNotes_ja.md](ReleaseNotes_ja.md)（日本語）と [ReleaseNotes.md](ReleaseNotes.md)（英語）に書く。
アプリの「リリースノート」で利用者が見るページと、Microsoft Store の「このバージョンの新機能」（listingData の `ReleaseNotes`）の文面を兼ねている。

- 新しいバージョンを上に足し、日本語と英語の両方を同じ内容にする（バージョンの並びがそろっていないと、`AppInfoFilesTests` が失敗する）
- バージョンの見出しの下の本文は、GitHub のページでコピーボタンが出るように、バージョンごとに 1 つのコードブロック（` ```text `）に入れる
- ストアには、コードブロックの中の本文を、そのまま貼り付ける。1,500 文字まで。
  ストアでは Markdown が効かないため、本文には箇条書き（`- `）のほかの記法（太字、リンク、見出しなど）を使わない
- 利用者が見るページなので、開発用のメモは書かない
- 配布済みのアプリも `master` のファイルを開く。ファイルの名前と場所は変えない。
  プッシュするとすぐに利用者に見えるため、次のバージョンの節は、提出の準備のときに足す

## Claude Desktop の拡張機能（.mcpb）

Claude Desktop に、ファイルをドラッグするだけでことリストを登録できる拡張機能。
中身は `tools\mcpb\manifest.json`、アイコン、短い説明だけで、入っていることリストを `kotolist mcp` で起動する。

1. リポジトリのフォルダーから次を実行する（Node.js が必要。初回は公式のツール `@anthropic-ai/mcpb` を取得する）。
   `artifacts\mcpb\kotolist.mcpb` ができる

   ```powershell
   node tools/mcpb/build.mjs
   ```

2. GitHub の Releases に、`kotolist.mcpb` という名前のまま添付する

- 使い方ガイドは `releases/latest/download/kotolist.mcpb` にリンクしている。**新しいリリースを作るたびに、中身が同じでも添付する**（添付しないと、リンクが切れる）
- 中身を変えたときは、`manifest.json` の `version` を、そのときのアプリのバージョンにする。変えていなければ、上げなくてよい
- ツールを足す・減らす・名前を変えるときは、`manifest.json` の `tools` も直す（そろっていないと、`McpbManifestTests` が失敗する）
- 開発版で試すときは `--dev` を付ける。`kotolist-dev` を起動する `kotolist-dev.mcpb` ができる
- 名前（`display_name`）は、Claude Desktop のログのファイル名にもなるので、英数字にする。`localization` の日本語は画面に出なかったので、説明は 1 つの文に英語と日本語を並べる

## ライセンス表示の更新

「ライセンス情報」ボタンで開く `src\KotoList.WinUI\ThirdPartyNotices.txt` は、
アプリと一緒に配布するソフトウェアのライセンスを、原文のまま並べたもの。
NuGet パッケージを追加・更新したときや、.NET のランタイム、Windows App SDK を更新したときは、このファイルも更新する。

ファイルは `tools\notices\build-notices.sh` で作る。

1. スクリプトに書いてあるパッケージのバージョン（フォルダー名と、冒頭の一覧・各節の見出し）を、
   使っているバージョンに書き換える。パッケージを追加したときは、節も追加する。
   実際に使っているバージョンは、`src\KotoList.WinUI\obj\project.assets.json` で確かめる
2. 一度ビルドして、NuGet のキャッシュにパッケージを取得しておく
3. Git Bash で、リポジトリのフォルダーから次を実行する。
   `src\KotoList.WinUI\ThirdPartyNotices.txt` が上書きされる

   ```bash
   bash tools/notices/build-notices.sh
   ```

4. テスト（`AppInfoFilesTests`）で、文字コード（BOM 付きの UTF-8）、改行（CRLF）、冒頭の一覧と節の番号がそろっていることを確かめる

各節の取り出し元は次のとおり。

- 各節の内容は、`%USERPROFILE%\.nuget\packages\<パッケージ名>\<バージョン>\` にある
  `LICENSE.txt`、`License.md`、`NOTICE.txt`、`ThirdPartyNotices.txt` などから取っている。
  .NET の節は `microsoft.netcore.app.runtime.win-x64` の `LICENSE.TXT` と `THIRD-PARTY-NOTICES.TXT`、
  Windows App SDK の付録は `microsoft.windowsappsdk.base` の `NOTICE.txt`
- パッケージにライセンスファイルが無いものは、それぞれのリポジトリの LICENSE を
  `tools\notices\licenses` に置いて、そこから取っている。パッケージを更新したら、そのバージョンのものに置き換える

  | ファイル | 対象のパッケージ | 取り出し元のリポジトリ |
  | --- | --- | --- |
  | `efcore-LICENSE.txt` | Microsoft.EntityFrameworkCore.*、Microsoft.Data.Sqlite | dotnet/efcore |
  | `sqlitepclraw-LICENSE.TXT` | SQLitePCLRaw.* | ericsink/SQLitePCL.raw |
  | `kiota-dotnet-LICENSE.txt` | Microsoft.Kiota.* | microsoft/kiota-dotnet |
  | `std-uritemplate-LICENSE.txt` | Std.UriTemplate | std-uritemplate/std-uritemplate |
  | `azure-sdk-for-net-LICENSE.txt` | Azure.Core | Azure/azure-sdk-for-net |
  | `msal-dotnet-LICENSE.txt` | Microsoft.Identity.Client.* | AzureAD/microsoft-authentication-library-for-dotnet |
  | `identitymodel-LICENSE.txt` | Microsoft.IdentityModel.* | AzureAD/azure-activedirectory-identitymodel-extensions-for-dotnet |
  | `recyclablememorystream-LICENSE.txt` | Microsoft.IO.RecyclableMemoryStream | microsoft/Microsoft.IO.RecyclableMemoryStream |
  | `mcp-csharp-sdk-LICENSE.txt` | ModelContextProtocol、ModelContextProtocol.Core | modelcontextprotocol/csharp-sdk |
  | `dotnet-extensions-LICENSE.txt` | Microsoft.Extensions.AI.Abstractions | dotnet/extensions |

- SQLite（パブリックドメイン）と Windows SDK の .NET プロジェクションの節は、スクリプトに直接書いている

## アイコンとパッケージ画像の作り直し

アプリのアイコン、タイル、スプラッシュ画面の画像（`src\KotoList.WinUI\Assets` の 67 枚の PNG）と、
exe とウィンドウのアイコン（`src\KotoList.WinUI\Assets\KotoList.ico`）は、
`tools\IconGenerator\generate-icons.cs` が図形だけで描いている（外部の画像や素材は使っていない）。
画像の種類と大きさは、StoreReleaseKit の `build-package-images.ps1` と同じ。

1. 絵柄を確かめる。出力先には作業用のフォルダーを指定する。`KotoList.ico`、256px と 1024px の PNG、確認用の `preview.png` ができる

   ```powershell
   dotnet run tools/IconGenerator/generate-icons.cs -- $env:TEMP\KotoListIcon
   ```

2. パッケージ画像と `KotoList.ico` を作る。`src\KotoList.WinUI\Assets` の画像が上書きされる。
   確認用のプレビュー（`%TEMP%\KotoListIcon\preview-package.png`）もできる

   ```powershell
   dotnet run tools/IconGenerator/generate-icons.cs -- --package src/KotoList.WinUI/Assets
   ```

3. ストアのアドオン「AI 連携」のアイコン（`addon-ai-tools.png`、300 x 300）を作る。アプリのアイコンに印を重ねて描くので、
   絵柄を変えたら作り直し、Partner Center にも入れ直す（[StoreAddOns.md](StoreAddOns.md)）

   ```powershell
   dotnet run tools/IconGenerator/generate-icons.cs -- --addon artifacts/store-images
   ```

- 画像の種類や大きさを変えたときは、`Package.appxmanifest` の指定も合わせて確認する
- ストアのページの「ストアのロゴ」には、手順 1 の 1024px の PNG を 300 x 300 などに縮小して使う

## ストアの宣伝用の画像

日本語のストアページに載せる宣伝用の画像（16:9 Super hero art、3840 x 2160）は、`tools\StoreImages\super-hero-art-ja.svg` から作る。
`render.ps1` が Microsoft Edge のヘッドレス モードで SVG を描き、透明な部分の無い 24 ビットの PNG にする（ストアの決まり）。

```powershell
pwsh tools\StoreImages\render.ps1 -Svg tools\StoreImages\super-hero-art-ja.svg -Out artifacts\store-images\ja-JP\super-hero-art.png
```

- 画像に載せてよいもの、いけないものは、docs/StoreListing.md の「宣伝用の画像」を参照する

## To Do の取り込み

Microsoft Entra ID にアプリを登録し、クライアント ID を `App.xaml.cs` の `MsTodoClientId` に設定する。
設定していないと、取り込みの画面で「準備ができていません」と表示される。

1. [Microsoft Entra 管理センター](https://entra.microsoft.com/) の「アプリの登録」→「新規登録」を開く
2. 次のように入力して登録する
   - 名前: `KotoList`（サインインと同意の画面に出る）
   - サポートされているアカウントの種類: 「任意の組織ディレクトリ内のアカウントと個人用 Microsoft アカウント」
   - リダイレクト URI: ここでは空のままにする
3. 「概要」の「アプリケーション (クライアント) ID」を控える
4. 「認証」（表示が「Authentication (Preview)」のこともある）→「プラットフォームを追加」→「モバイル アプリケーションとデスクトップ アプリケーション」で、
   カスタム リダイレクト URI に `ms-appx-web://Microsoft.AAD.BrokerPlugin/<クライアント ID>` を追加する（WAM でサインインするため）。
   これが無いと、サインインの画面が出ずに失敗し、ログに `WAM_provider_error_2156265475` が残る
5. 「API のアクセス許可」で、Microsoft Graph の委任されたアクセス許可 `Tasks.Read` を追加する（`User.Read` は最初から入っている）。
   書き込みの権限（`Tasks.ReadWrite`）は追加しない
6. 控えたクライアント ID を `MsTodoClientId` に設定する（クライアント ID は秘密の値ではないので、コードに書いてよい）

### Apple 版との共用（消さないこと）

この登録 `KotoList` は、Apple 版（`SystemAzmax/KotoList-Apple`）の OneDrive での同期でも使う（2026-12-23 に決定）。
同期のアプリ専用フォルダーの名前は登録名で決まり、Windows 版の同期フォルダー `Apps\KotoList` と同じにする必要があるため、登録を分けず、名前も変えない（[同期の形式](sync-format.md) 2 章）。

Apple 版のために足した次のものは、Windows 版では使わないが、**消さない**。消すと Apple 版でサインインや同期ができなくなる。

- リダイレクト URI: `msauth.com.systemazmax.KotoList://auth`
- Microsoft Graph の委任されたアクセス許可: `Files.ReadWrite.AppFolder`、`offline_access`

Windows 版は、サインインのときに `Tasks.Read` だけを求めるので、これらを足しても動きと同意の画面は変わらない。

### 登録に使うアカウント

アプリを登録するディレクトリと、取り込むときにサインインするアカウントは別でよい（手順 2 で個人用アカウントも受け付けるため）。

- 個人用 Microsoft アカウントだけでは、アプリを登録するディレクトリが無い。
  [Azure の無料アカウント](https://azure.microsoft.com/pricing/purchase-options/azure-account)に申し込むと、ディレクトリが作られ、その管理者になる
- Entra 管理センターにサインインするには、ディレクトリ用の多要素認証が要る。
  Authenticator では、個人用アカウントのコード（8 桁）とは別の「職場または学校アカウント」（6 桁）として登録される。
  これを失うと、管理者が自分 1 人のディレクトリには入れなくなる（Microsoft のサポートでの本人確認が要る）ので、電話番号など予備の確認方法も登録しておく
- 申し込みやサインインで、ほかの Microsoft アカウントに自動でサインインしてしまうときは、InPrivate ウィンドウで行う
