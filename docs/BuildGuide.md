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

Microsoft Entra ID にアプリを登録し（個人の Microsoft アカウントと職場・学校アカウントの両方、スコープは `Tasks.Read`）、
クライアント ID を `App.xaml.cs` の `MsTodoClientId` に設定する。
