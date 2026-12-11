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

## テスト

```
dotnet test
```

テストは Microsoft.Testing.Platform で動く（`global.json` の `test.runner`）。

## データベースのマイグレーション

スキーマ（`KotoList.Data.Local` のエンティティの設定）を変えたら、マイグレーションを追加する。
起動時に `LocalDatabaseInitializer` が自動で適用する。

```
dotnet tool restore
dotnet ef migrations add <名前> --project src/KotoList.Data.Local --output-dir Migrations
```

## ストア版のパッケージ

`Package.appxmanifest` の Identity（Name / Publisher）は仮の値。
Partner Center でアプリ名を予約したら、Visual Studio の「パッケージ化と公開」→「アプリケーションをストアと関連付ける」で書き換える。
リリースのときは `Directory.Build.props` の `Version` と、`Package.appxmanifest` の Identity の `Version` を同じ値にする。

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

アプリを登録するディレクトリと、取り込むときにサインインするアカウントは別でよい（手順 2 で個人用アカウントも受け付けるため）。

- 個人用 Microsoft アカウントだけでは、アプリを登録するディレクトリが無い。
  [Azure の無料アカウント](https://azure.microsoft.com/pricing/purchase-options/azure-account)に申し込むと、ディレクトリが作られ、その管理者になる
- Entra 管理センターにサインインするには、ディレクトリ用の多要素認証が要る。
  Authenticator では、個人用アカウントのコード（8 桁）とは別の「職場または学校アカウント」（6 桁）として登録される。
  これを失うと、管理者が自分 1 人のディレクトリには入れなくなる（Microsoft のサポートでの本人確認が要る）ので、電話番号など予備の確認方法も登録しておく
- 申し込みやサインインで、ほかの Microsoft アカウントに自動でサインインしてしまうときは、InPrivate ウィンドウで行う
