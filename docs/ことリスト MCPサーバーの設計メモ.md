# ことリスト MCPサーバーの設計メモ（ローカル版）

2026年12月28日 作成 · 2026年12月29日 ローカル版に書き直し · @マサ

Windows 版ことリストに、AI のアプリからタスクを読み書きできる MCP サーバーを同梱します。MCP サーバーは利用者の PC の中だけで動き、アプリと同じデータベースを読み書きします。サーバーもサインインも要らず、開発者は利用者のデータに触れません。

このメモは、コード（コミット 7f5474b）と公式の文書を読んで書いたものです。まだビルドも実行もしていません。動かして確かめるまで分からないことには「要確認」と付け、段階 0（9 章）で試します。

最初の案（Azure に置くクラウド版）は見送りました。理由は 11 章にあります。

## 1. 設計の案

| 項目 | 内容 | 理由 |
| --- | --- | --- |
| 読み書きするデータ | アプリのデータベース `kotolist.db` を直接 | 同期をオンにしていない人も使える（3 章） |
| 実行ファイル | `KotoList.exe` を `mcp` という引数で起動する | 今のパッケージの作り（単一プロジェクトの MSIX）は exe を 1 つしか入れられない（4 章） |
| 削除のツール | 最初は出さない | 読み書きが安定してから足しても遅くない |
| 出す版 | 1.2.0 より後の版 | iCloud Drive の同期（1.2.0）と分け、問題が起きたときに原因を絞りやすくする |

## 2. 全体の構成

```text
AI のアプリ（Claude Desktop、Claude Code、VS Code など）
   │ 起動して、標準入出力（stdio）でやり取り
   ▼
KotoList.exe mcp  ……… 画面を出さない MCP サーバー
   │ TaskService（アプリと同じ操作の決まり）
   ▼
kotolist.db  ◄────────►  KotoList.exe（ふだんの画面）
                              │ 今までどおりの同期
                              ▼
                         OneDrive / iCloud Drive ◄► ほかの端末
```

- MCP サーバーは、AI のアプリが必要なときに起動し、終わると止まります。ことリストの画面は開いていなくても使えます。
- MCP サーバー自身は、インターネットに接続しません（ライセンスの確認で Windows のストアの機能を使うのを除く）。
- 使えるのは、ことリストを入れた PC の AI のアプリだけです。スマホや Web の AI からは使えません。ストアの説明にも、はっきり書きます。

## 3. データの読み書き

### なぜデータベースを直接使うか

| 案 | 良い点 | 困る点 |
| --- | --- | --- |
| **アプリのデータベースを直接**（採用） | 同期していなくても使える。すぐ反映される。書き込みが SQLite で守られる | アプリと同時に書くときの順番待ちが要る |
| 同期フォルダーを「もう 1 台の端末」として | アプリとぶつからない | **同期をオンにしていない人が使えない**。反映まで時間がかかる。途中で失敗したときの扱いが難しい |
| 動いているアプリに頼む（パイプなど） | 排他が 1 か所で済む | アプリを起動していないと使えない |

### 守ること

| 場面 | すること |
| --- | --- |
| 変更 | 必ず `TaskService` を通す。並び順、繰り返しの次の回、更新日時の決まりを 2 か所に書かない |
| アプリと同時に変えたとき | 排他を**プロセスをまたぐもの**にする（下の節） |
| データベースが無い | 作らずに「ことリストを一度起動してください」と返す |
| データベースの形が古い・新しい | 移行（マイグレーション）はしない。アプリの更新後にまだ起動していないときも、同じ文を返す |
| 既定のリスト | MCP サーバーからは作らない。アプリが起動時に作る |
| 同期 | MCP サーバーからは行わない。同期の状態のファイルを 2 つのプロセスで書かないため |

### プロセスをまたぐ排他

`TaskService` は「読んで、書き換えて、保存する」を 1 つずつ行いますが、その順番待ちは同じプロセスの中でしか効きません。このまま 2 つのプロセスで動かすと、後から保存したほうが、先の変更を古い値で上書きすることがあります。

- データベースと同じフォルダーにロック用のファイルを置き、変更の間だけ排他で開きます。プロセスが途中で落ちても、Windows がロックを外します。
- `TaskService.RunExclusiveAsync` の中で使います。同期で受け取った変更の保存（`ILocalChangeGate`）も同じ所を通るので、一緒に守られます。
- **バックアップの読み込みと To Do の取り込みは、今はこの排他を通っていません**。同じロックを取るように直します。
- 待つのは最長 10 秒ほどにし、超えたら「少し待ってから、もう一度試してください」と返します。

### 画面、同期、リマインダーへの反映

| ことリストの状態 | 画面と同期 | リマインダー |
| --- | --- | --- |
| 開いている | MCP サーバーが名前付きイベントで知らせる。アプリは編集中の内容を保存し、一覧を読み直して、2 秒後の同期を予約する | MCP サーバーが予約する（要確認） |
| 閉じている | 次に開いたときに反映し、同期する | 同上。予約できなければ、次に開いたときに予約される |

- 読み直しは、同期で受け取ったときの処理（`SaveTextForSyncAsync`、`ReloadAfterSyncAsync`）を使い回せます。
- ことリストを閉じている間は、AI で変えた内容がほかの端末に届きません。使い方ガイドに書きます。
- 予約トーストはアプリ単位で管理されます。同じ exe、同じアプリの ID で動かせば、`ToastReminderScheduler` をそのまま使える見込みです。

## 4. 実行ファイルと配り方

[単一プロジェクトの MSIX](https://learn.microsoft.com/windows/apps/windows-app-sdk/single-project-msix) は、1 つの exe しか入れられません。

| 案 | 良い点 | 困る点 |
| --- | --- | --- |
| **`KotoList.exe` に `mcp` の引数を足す**（第 1 候補） | パッケージの作りを変えない。通知とライセンスの確認をアプリと同じ ID で行える | 画面用の exe で標準入出力が使えるかは要確認。起動の入口（`Main`）を自分で書く |
| MCP 用の exe を別に作る（予備） | 軽く、役割が分かれる | パッケージ用のプロジェクトを足す。通知を出すアプリの ID が変わるおそれがある |

- `Main` で引数を見て、`mcp` なら画面の部品（XAML）を作る前に MCP サーバーへ分かれます。
- アプリ実行エイリアス `kotolist.exe` をマニフェストに足し、AI のアプリから名前だけで起動できるようにします。開発版（`Package.Debug.appxmanifest`）は、ぶつからないよう `kotolist-dev.exe` にします。2 つのマニフェストの違いを確かめる `AppInfoFilesTests` も直します。
- webDeza は、`webdeza-mcp` というエイリアスで MCP サーバーを配っています。使い方ガイドの登録手順と困ったときの説明は、これを元にします。
- 標準出力は MCP のやり取り専用です。ログは今と同じログのフォルダーの別ファイルに書き、件数と処理時間だけを残します。題名やメモは書きません。
- AI のアプリが MCP サーバーを動かしたままだと、ストアからの更新に影響するおそれがあります（要確認）。

### 登録のしかた

Claude Code：

```text
claude mcp add --scope user kotolist -- kotolist mcp
```

Claude Desktop（`claude_desktop_config.json`）：

```json
{
  "mcpServers": {
    "kotolist": { "command": "kotolist", "args": ["mcp"] }
  }
}
```

設定画面に、この内容をコピーするボタンを置きます。Windows には、パッケージに入れた MCP サーバーを自動で登録する[仕組み](https://learn.microsoft.com/windows/ai/mcp/servers/mcp-server-overview)がありますが、まだプレビューなので、正式版になってから考えます。

## 5. 公開するツール

**読む**

| ツール | 引数 | 返すもの |
| --- | --- | --- |
| `list_lists` | なし | リストの ID、名前、絵文字、既定か、未完了の件数 |
| `list_tasks` | `listId` か `smartList`（myDay / important / planned / all / completed）、`includeCompleted`、`limit` | タスクの一覧（ID、題名、期限、重要、今日の予定、完了） |
| `search_tasks` | `query`、`includeCompleted`、`limit` | 同上（題名、メモ、ステップの部分一致） |
| `get_task` | `taskId` | 1 件の全項目とステップ |

**書く**

| ツール | 引数 | 使う `TaskService` のメソッド |
| --- | --- | --- |
| `create_task` | `title`、`listId`（省略なら既定のリスト）、`note`、`dueDate`、`reminderAt`、`important`、`myDay`、`recurrence`、`steps[]` | 新しく作る `CreateTaskAsync`（下に説明） |
| `update_task` | `taskId` と変える項目だけ。空にする項目は `clear[]` に名前で渡す。`listId` を渡すと移動 | `RenameTaskAsync`、`SetDueDateAsync`、`MoveTaskToListAsync` など |
| `set_task_completed` | `taskId`、`completed` | `SetCompletedAsync` |
| `add_step` / `update_step` | `taskId`、`title` / `stepId`、`title`、`completed` | `AddStepAsync`、`RenameStepAsync`、`SetStepCompletedAsync` |
| `create_list` / `rename_list` | `name` / `listId`、`name` | `CreateListAsync`、`RenameListAsync` |

**消す（後で考える）**：`delete_task`、`delete_step`、`delete_list`。出すときは `destructiveHint` を付けます。

細かい決まり：

- `create_task` は、今ある `AddTaskAsync` と `SetNoteAsync` などを順に呼ぶと、途中で失敗したときに中途半端なタスクが残ります。全項目を 1 回で保存する `CreateTaskAsync` を `TaskService` に足します。
- `AddTaskAsync` は、リストがあるかを確かめません。`CreateTaskAsync` では確かめて、分かりやすいエラーにします。
- 完了にしたタスクをその場に残すか、すぐ移すかは、アプリの設定（`MoveCompletedTasksImmediately`）に合わせます。
- 期限を消すと、繰り返しも外れます（今の決まり）。結果に書いて AI に伝えます。
- 日付は `YYYY-MM-DD`、時刻は時差付きで受け取ります。時差が無ければ PC の時刻とみなします。
- 書くツールは、書いた後の 1 件を返します。AI が結果を確かめられ、二重の登録に気付けるようにするためです。
- `limit` の既定は 50 件。続きがあるときは、残りの件数を返します。
- すべてのツールに `title` と、`readOnlyHint` か `destructiveHint` を付けます。AI のアプリが、書く前に利用者に確認できるようにするためです。
- ツールの説明は英語、利用者の目に触れるエラーの文は日本語と英語を用意します。

## 6. 書くツールの利用の判定

- 書くツールは、呼ばれるたびに、使えるかどうかの判定を通します。読むツールは通しません。
- 判定は、今ある `StoreEntitlementService` を元に作ります。今の `IEntitlementService` は同期専用なので触らず、AI 連携用のインターフェイスを別に作ります。
- オフラインのときは、[Windows が覚えているライセンス](https://learn.microsoft.com/uwp/api/windows.services.store.storecontext.getapplicenseasync)で判定されます。
- 使えないときは何も書かず、設定画面の「AI 連携」を案内する文を返します。書くツールは、使えないときも一覧に出します。
- 確かめられなかったとき（ストアのエラーなど）は、「使えない」と決め付けず、確かめられなかったことを伝えて書きません。
- ストアの画面は、ウィンドウのあるアプリの側だけで出します。MCP サーバーからは出しません。

### 設定画面の「AI 連携」

1. できることの短い説明と、使えるのはこの PC の AI のアプリだけという注意
2. 書くツールを使えるかどうかの状態
3. 登録用のコマンドと設定のコピー
4. 使い方ガイドへのリンク

## 7. プライバシー

「開発者はサーバーを持たず、データを受け取らない」という今の約束は変わりません。ただし、**AI が読んだタスクの内容は、利用者が選んだ AI のサービスに送られることがあります**。次のものに書き足します。

- プライバシーポリシー（日本語と英語）：AI 連携の節。登録しなければ動かないこと、AI のサービスに渡った内容はその会社の決まりに従うこと
- 設定画面とストアの説明：同じ内容を 1 文で

タスクの題名やメモには、ほかの人の文章を貼り付けていることもあります。その中の指示に AI が従ってしまうおそれがあるので、使い方ガイドでは、書くツールを「毎回確認」にしておくことをすすめます。

## 8. 新しく作るもの

```text
src/KotoList.Mcp/                net10.0 のライブラリ（Windows に依存しない）
  Tools/ReadTools.cs             読むツール
  Tools/WriteTools.cs            書くツール
  IAiToolsEntitlement.cs         書くツールを使えるかの判定の約束
  Resources（日本語と英語）      エラーの文
src/KotoList.WinUI/
  Program.cs                     起動の入口。mcp なら画面を出さない
  Services/AiToolsEntitlement.cs ストアのライセンスでの判定
  Views/SettingsView             「AI 連携」の項目
tests/KotoList.Mcp.Tests/
```

| 今あるもの | すること |
| --- | --- |
| `KotoList.Core` の `TaskService` | `CreateTaskAsync` を足す。プロセスをまたぐ排他を足す |
| バックアップの読み込み、To Do の取り込み | 同じ排他を通す |
| `KotoList.Data.Local` | そのまま使う。移行が済んでいるかの確認だけ足す |
| `SyncViewModel`、`ShellPage` | MCP サーバーからの知らせを受けて、読み直しと同期の予約をする |
| `ToastReminderScheduler` | そのまま使う（要確認） |
| `KotoList.Sync`、同期の形式 | 変えない |

MCP の部分は、公式の C# SDK [ModelContextProtocol](https://www.nuget.org/packages/ModelContextProtocol) を使います。版は、作り始めるときの最新の安定版にします。

## 9. 作る順番と試し方

| 段階 | すること | 次に進む条件 |
| --- | --- | --- |
| 0. 下調べ | 小さな試作で、下の 5 つを確かめる | 答えがこのメモに書いてあり、4 章の案が決まっている |
| 1. 読む | 読むツール 4 つ | 件数、並び、題名が画面と合う |
| 2. 書く | 排他、書くツール、画面への反映。利用の判定はまだ付けない | テストが通り、開発版で数日使って問題がない |
| 3. 公開の準備 | 利用の判定、設定画面、文書、ストアの掲載情報 | 判定のとおりに書ける・書けないが切り替わり、起動し直さなくても反映される |
| 4. 公開後 | 削除のツールやクラウド版を考える | 必要になってから |

**段階 0 で確かめること**

- [ ] エイリアスから起動した `KotoList.exe mcp` で、標準入出力のやり取りができる
- [ ] そのときに、アプリと同じデータのフォルダーが使える
- [ ] MCP サーバーから予約したリマインダーが鳴り、押すとことリストが開く
- [ ] 画面を出さずに、ストアのライセンスを確かめられる
- [ ] MCP サーバーが動いている間に、アプリを更新できる

**テスト**

- 2 つのプロセスから同じタスクの別の項目を同時に変えて、両方の変更が残る
- ロックを持ったプロセスが落ちても、もう一方が続けて書ける
- 繰り返しのタスクを完了にすると、次の回が 1 件だけできる
- バックアップの読み込み中は、MCP サーバーから書けない
- 判定で使えないときと、確かめられなかったときに、データベースが変わらない
- データベースが無い、形が古い、形が新しいときに、何も作らず何も変えない
- ツールの一覧と引数の形を、MCP Inspector で確かめる

ストアのライセンスは、[ストアに公開したアプリでしか試せません](https://learn.microsoft.com/windows/uwp/monetize/in-app-purchases-and-trials)。それまでは、判定を差し替えて確かめます。

## 10. 公開するときに直す文書

| 文書 | 直すこと |
| --- | --- |
| `KotoList-design.md` | AI 連携の章を足す |
| `StoreListing.md` | 説明を足す。検索語にほかの製品の名前を入れない決まりは守る |
| `PrivacyPolicy.md` | 7 章の内容 |
| `UserGuide.md`、`UserGuide_ja.md` | 登録のしかた、ツールの一覧、困ったとき |
| `README.md`、`README_ja.md`、`ReleaseNotes.md` | 機能の紹介 |
| `BuildGuide.md`、`ThirdPartyNotices.txt` | 開発版での試し方、SDK のライセンス |

## 11. 見送った案：クラウド版

Azure にサーバーを置き、OneDrive の同期フォルダーを Microsoft Graph で読み書きする案です。スマホや Web の AI からも使えますが、次の理由で見送りました。

- サーバーの費用と運用が続く。
- 利用者の OneDrive に入るためのトークンを預かり、障害や漏えいに応える責任が生まれる。
- 「開発者はサーバーを持たない」という約束を書き直すことになる。
- OAuth サーバーなど、同期と関係のない作業が一番重い。

スマホから使いたいという声が多ければ、考え直します。ツールの形（5 章）は、そのまま使えます。そのときは、元の案の次の点を直します。

- **途中で失敗した書き込み：** データを毎回捨てる作りでは、書けなかった続きが失われます。たとえば繰り返しのタスクで、完了だけ書けて次の回が書けないと、やり直しても次の回は作られません。
- **Graph の読み書き：** Apple 版の `GraphSyncFileSystem.swift` に動いている実装があるので、それを移します。

## 12. 出典

- パッケージ：[単一プロジェクトの MSIX](https://learn.microsoft.com/windows/apps/windows-app-sdk/single-project-msix)、[アプリ実行エイリアス](https://learn.microsoft.com/windows/apps/desktop/modernize/desktop-to-uwp-extensions)
- ライセンス：[アプリ内購入と試用](https://learn.microsoft.com/windows/uwp/monetize/in-app-purchases-and-trials)、[ライセンスの確認](https://learn.microsoft.com/windows/uwp/monetize/get-license-info-for-apps-and-add-ons)
- リポジトリの中：`docs/KotoList-design.md`、`docs/sync-format.md`
