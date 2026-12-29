# ことリスト（KotoList）

[English](README.md) | 日本語

Microsoft To Do からの移行先になる、シンプルで軽い Windows 向けのタスク管理アプリ。英語名は KotoList で、表示言語が日本語以外の Windows では、この名前で表示されます。

## 主な機能

- Microsoft To Do からリストとタスクをまとめて取り込む（To Do のデータは読み取るだけで、変更しない）
- リストとタスクの作成、ステップ、メモ、期限、繰り返しの設定
- リマインダーを Windows の通知で知らせる（アプリを閉じていても届く）
- 「今日の予定」「重要」「予定」「すべて」「完了済み」でタスクをまとめて表示
- タイトル・メモ・ステップを対象にした検索、キーボードのショートカット
- OneDrive か iCloud Drive を使って、ほかの Windows のパソコンや iPhone・iPad・Mac とリストとタスクを同期する（Windows 版は無料。iCloud Drive は 1.2.0 以降）
- MCP に対応した AI のアプリ（Claude など）から、PC の中のリストとタスクを読んだり、追加・変更したりする（1.3.0 以降。読むのは無料、追加・変更には買い切りのアドオンが必要）
- すべてのデータを JSON ファイルにバックアップ・復元
- データは利用者の端末と、利用者自身の OneDrive か iCloud Drive にだけ保存し、開発者には送らない。アカウントの登録や広告は無い。AI のアプリとつないだときは、AI が読んだ内容がその AI のサービスに送られることがある

## 使い方

Microsoft Store からインストールし、スタート メニューから「ことリスト」を起動する。
入力欄にタスクを書いて Enter で追加し、タスクを選ぶと右側に詳細が開く。

設定の項目や困ったときの対処は [使い方ガイド](docs/UserGuide_ja.md) にまとめている。AI のアプリから使う方法は、ガイドの [AI 連携](docs/UserGuide_ja.md#ai-連携) に書いている。

## プライバシー

ことリストは個人情報を集めない。詳しくは [プライバシーポリシー](docs/PrivacyPolicy.md) を参照。

## お問い合わせ

不具合の報告や要望は [GitHub Issues](https://github.com/SystemAzmax/KotoList/issues) で受け付けている。

## 開発者向け

- 設計書: [docs/KotoList-design.md](docs/KotoList-design.md)
- ビルド手順: [docs/BuildGuide.md](docs/BuildGuide.md)

### ソリューション構成

| プロジェクト | 内容 |
|---|---|
| `src/KotoList.Core` | ドメインモデル、インターフェース、ドメインロジック（依存なし） |
| `src/KotoList.Data.Local` | EF Core + SQLite によるリポジトリの実装 |
| `src/KotoList.Import.MsTodo` | Microsoft To Do からの取り込み（Microsoft Graph + MSAL） |
| `src/KotoList.Mcp` | AI のアプリからタスクを読み書きする MCP サーバー（Windows に依存しない net10.0） |
| `src/KotoList.Sync` | OneDrive か iCloud Drive のフォルダーを使った同期（Windows に依存しない net10.0。形式は [docs/sync-format.md](docs/sync-format.md)） |
| `src/KotoList.ViewModels` | ViewModel（UI 非依存、net10.0） |
| `src/KotoList.WinUI` | Windows 版の UI（WinUI 3、単一プロジェクト MSIX）、Windows 固有のサービス、DI の構成 |
| `tests/*` | xUnit v3 + Shouldly + NSubstitute |

依存の向き: `WinUI → ViewModels → Core`、`WinUI → Data.Local / Import.MsTodo / Mcp / Sync → Core`
