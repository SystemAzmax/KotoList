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

## To Do の取り込み

Microsoft Entra ID にアプリを登録し、クライアント ID を `App.xaml.cs` の `MsTodoClientId` に設定する。
設定していないと、取り込みの画面で「準備ができていません」と表示される。

1. [Microsoft Entra 管理センター](https://entra.microsoft.com/) の「アプリの登録」→「新規登録」を開く
2. 次のように入力して登録する
   - 名前: `KotoList`（サインインと同意の画面に出る）
   - サポートされているアカウントの種類: 「任意の組織ディレクトリ内のアカウントと個人用 Microsoft アカウント」
   - リダイレクト URI: ここでは空のままにする
3. 「概要」の「アプリケーション (クライアント) ID」を控える
4. 「認証」→「プラットフォームを追加」→「モバイル アプリケーションとデスクトップ アプリケーション」で、
   カスタム リダイレクト URI に `ms-appx-web://Microsoft.AAD.BrokerPlugin/<クライアント ID>` を追加する（WAM でサインインするため）
5. 「API のアクセス許可」で、Microsoft Graph の委任されたアクセス許可 `Tasks.Read` を追加する（`User.Read` は最初から入っている）。
   書き込みの権限（`Tasks.ReadWrite`）は追加しない
6. 控えたクライアント ID を `MsTodoClientId` に設定する（クライアント ID は秘密の値ではないので、コードに書いてよい）
