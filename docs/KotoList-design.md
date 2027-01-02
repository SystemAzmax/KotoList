# ことリスト（KotoList）設計書

- 版：0.1（初版）
- 作成日：2026-12-10
- 発行元：あずま屋（日本語と英語で同じ）
- 開発元：SystemAzmax（プライバシーポリシー、著作権表記、ストアの「開発元」）

---

## 1. 概要

| 項目 | 内容 |
|---|---|
| ストア表示名（日本語） | ことリスト |
| 英語名／開発コード | KotoList |
| 名前空間 | `KotoList.*` |
| 種別 | タスク管理アプリ |
| 対象 | Microsoft To Do（2027年6月30日提供終了）からの移行先を探す人、シンプルなタスク管理を求める人 |
| 配布 | Microsoft Store（MSIX） |

### 1.1 コンセプト
- To Do から移ってきても迷わない、シンプルで軽いタスク管理
- 目玉機能は **To Do からのワンクリック取り込み**
- Windows 版は、端末間の同期（v2。1.1.0）も含めて無料。1.3.0 で足す AI 連携の、追加・変更だけを買い切りのアドオンにする（10.4）。Apple 版（iPhone、iPad、Mac、Apple Watch、Apple TV）を、試用期間のある有料のアプリにする（2026-12-22 に決定。10.2、10.3）

### 1.2 アプリ名に関する注意
- 「To Do」「Microsoft」はアプリ名・アイコンに使わない（商標）。ストアの説明文で「Microsoft To Do からの取り込みに対応」と書くことは可
- Partner Center で「ことリスト」「KotoList」の名前を早めに予約する

---

## 2. リリース方針とスコープ

| フェーズ | 内容 | 課金 |
|---|---|---|
| **v1** | Windows 版。ローカル保存のみ。To Do 取り込み | 無料 |
| **v2（1.1.0）** | 設定画面の改善（2.3）と、OneDrive のフォルダーを使った端末間同期（Windows 同士） | 無料（同期も無料） |
| **1.2.0** | 同期先に iCloud Drive を足す（10.1、10.3）。日付が変わったときの表示の直し | 無料 |
| **Apple 版（2026-12-22 に着手）** | iPhone、iPad、Mac、Apple Watch、Apple TV（SwiftUI。2.2、10.3）。同期先に iCloud Drive を足す | Windows 版は無料のまま。Apple 版は試用期間のある有料のアプリ（10.3） |
| **将来** | Android（作るかは未定） | — |

**v1 の目標公開時期：2027年春**（To Do の提供終了より十分前）

v2 の作業の順番と、それぞれの終わりの条件は、[v2 実装計画書](KotoList-v2-plan.md)に書く。Apple 版の計画は、Apple 版の非公開のリポジトリ（`SystemAzmax/KotoList-Apple`）に置く。

### 2.1 Android 等への拡張に備える原則
- UI 以外（モデル・保存・同期・取り込み・ViewModel）は **Windows 非依存の .NET ライブラリ**にする
- Windows 固有 API（通知、ファイルパス、ストア課金）は**インターフェースの裏に隠し**、実装を WinUI プロジェクト側に置く

### 2.2 Apple 版の UI 技術（2026-12-22 に見直し）
- Apple 版（iPhone、iPad、Mac、Apple Watch、Apple TV）は、かんたんルーレットの Apple 版と同じく **SwiftUI**（Swift）で作る
- 理由
  - Apple Watch と Apple TV まで出したい。.NET（Uno Platform）は Apple Watch に対応していない
  - かんたんルーレットの Apple 版で、Mac に SSH でつないでコマンドでビルドとテストをする作業の流れ、Swift での OneDrive（Microsoft Graph）と iCloud Drive の同期、App Store への提出までの経験がある
  - それぞれの端末らしい見た目と操作にしやすい。通知、StoreKit、iCloud なども、そのまま使える
- 引き換えになること：UI 以外のコード（モデル、繰り返しの計算、スマートリスト、並び順、同期の合わせ方）を Swift で書き直す。Windows 版と食い違わないように、Windows 版の C# のコードで期待値を出した共通のテストケース（JSON）で、両方の実装を確かめる（かんたんルーレットと同じやり方）
- リポジトリ：Windows 版（このリポジトリ）は公開のまま。Apple 版は非公開のリポジトリ `SystemAzmax/KotoList-Apple` に置く（かんたんルーレットと同じ分け方）。Apple 版のプライバシーポリシーとサポートのページは、このリポジトリの `docs/` に置く
- 見送った案：Uno Platform（2026 年 12 月に一度決め、2026-12-22 に見直した）。WinUI の XAML と C# のコードをそのまま使えるのが利点だったが、Apple Watch に対応していないこと、iOS では EF Core が実行時にモデルを組み立てられないという報告があることなどから見送った。.NET MAUI は、XAML の書き方が違い、画面を書き直す必要があるため、先に見送っていた
- Android 版を作るときの UI の技術は、作ると決めたときに決める（Uno Platform も候補）

### 2.3 v2 で最優先で行うこと（2026 年 12 月に決定）
v2 では、同期（10 章）より先に、設定画面の次の 2 つを行う。

#### 2.3.1 ボタンの幅をそろえる
- 設定画面のボタン（To Do から取り込む、エクスポート、インポート、このアプリについて、ライセンス情報、使い方）を、すべて「このアプリについて」と同じ幅（180。英語の「License information」が収まる幅）にする
- 状況：コードでは対応済み（2026-12-11。`SettingsView.xaml` の `SettingsButtonStyle`）。
  ストアに出した 1.0.0 はその前に作ったパッケージのため、「アプリの情報」の 3 つ以外のボタンは文字に合わせた幅になっている。次にストアに出すパッケージで反映される
- これから設定画面に足すボタンにも `SettingsButtonStyle` を使う。横に並べるボタン（「AI 連携」のコピー、「バックアップ」、「アプリの情報」）は、幅が足りないときに列を減らすため、`UniformWrapPanel` と `SettingsWrapButtonStyle`（180 以上で、文字が長ければ広がる）を使う
- 案内の帯の中の「今すぐ再起動」だけは、ウィンドウが狭いと 180 では切れるので、文字に合わせた幅にする
- 選択欄（言語、起動時に表示するリスト、同期先）の最小の幅は 260。ウィンドウの幅が 600 より狭いときは 180 にして、右端が切れないようにする
- ウィンドウの最小の幅は 520（拡大率 100% のとき）。メニューを開いたままでも、横に並べるボタンが 1 列で収まり、文字が切れない幅（`MainWindow.xaml.cs` の `MinimumWidth`）

#### 2.3.2 表示言語の切り替え
- 設定画面に「言語」の項目を足し、次の 3 つから選べるようにする

  | 選択肢 | 動き |
  |---|---|
  | Windows の設定に合わせる（既定） | 今と同じ。日本語の環境では日本語、それ以外では英語 |
  | 日本語 | Windows の言語にかかわらず日本語 |
  | English | Windows の言語にかかわらず英語 |

  - 「日本語」「English」は、画面の言語にかかわらず、その言語自身の名前で書く（読めない言語を選んでしまっても戻せるように）
- 選んだ値は `IAppSettings`（パッケージのローカル設定）に保存する
- 反映のしかた
  - 起動時に、保存した言語を `PrimaryLanguageOverride` と `CultureInfo` に設定する。
    開発用の `--language=` 引数（`App.ApplyLanguageArgument`）と同じ方法にし、引数があれば引数を優先する
  - 画面の文字列は起動時に読み込むため、反映には再起動が要る。言語を変えたら「再起動すると反映されます」と表示し、
    その場で再起動するボタンを出す（Windows App SDK の `AppInstance.Restart`）
  - 日付と曜日の書式、ウィンドウのタイトルと「このアプリについて」のアプリ名（resw の `DisplayCulture` で決めている）も、選んだ言語にそろう
  - 予約済みのリマインダー通知は、予約したときの言語の文のまま残るので、言語を変えて起動したときに予約し直す
  - スタートメニューやタスクバーのアプリ名は Windows の言語で決まり、アプリからは変えられない。設定画面に注記する
- 文字列は、日本語と英語の resw に同時に足す
- テスト：設定の保存と読み込み、選んだ値から言語のコード（`ja-JP`／`en-US`／指定なし）への変換を、ViewModel とサービスで確かめる

---

## 3. 技術構成

| 項目 | 採用技術 |
|---|---|
| ランタイム | .NET 10（LTS） |
| UI（Windows） | WinUI 3（Windows App SDK 最新安定版） |
| MVVM | CommunityToolkit.Mvvm |
| DI | Microsoft.Extensions.DependencyInjection／Hosting |
| ローカル DB | SQLite（EF Core 10 + Microsoft.EntityFrameworkCore.Sqlite） |
| To Do 取り込み | Microsoft Graph（Microsoft.Graph SDK）＋ MSAL（Microsoft.Identity.Client） |
| ログ | Microsoft.Extensions.Logging |
| テスト | xUnit ＋ FluentAssertions（または Shouldly）＋ NSubstitute |
| パッケージ | MSIX（単一プロジェクト MSIX） |

---

## 4. ソリューション構成

```
KotoList.sln
├─ src/
│  ├─ KotoList.Core/            # ドメインモデル、インターフェース、ドメインロジック（依存なし）
│  ├─ KotoList.Data.Local/      # EF Core + SQLite によるリポジトリ実装
│  ├─ KotoList.Import.MsTodo/   # Microsoft To Do 取り込み（Graph API）
│  ├─ KotoList.Mcp/             # AI のアプリからタスクを読み書きする MCP サーバー（net10.0。10.4。設計は「ことリスト MCPサーバーの設計メモ.md」）
│  ├─ KotoList.Sync/            # 端末間の同期（ファイルの形と合わせ方。net10.0。10 章）
│  ├─ KotoList.ViewModels/      # ViewModel（UI 非依存、net10.0）
│  └─ KotoList.WinUI/           # Windows 版 UI、Windows 固有サービス実装、DI 構成
└─ tests/
   ├─ KotoList.Core.Tests/
   ├─ KotoList.Data.Local.Tests/
   ├─ KotoList.Import.MsTodo.Tests/
   ├─ KotoList.Mcp.Tests/
   ├─ KotoList.Sync.Tests/
   └─ KotoList.ViewModels.Tests/
```

### 4.1 依存関係ルール
```
WinUI ──▶ ViewModels ──▶ Core
  │                      ▲
  ├──▶ Data.Local ───────┤
  ├──▶ Import.MsTodo ────┤
  ├──▶ Mcp ──────────────┤
  └──▶ Sync ─────────────┘
```
- `Core` は他のどのプロジェクトにも依存しない
- `ViewModels` は `Core` のみに依存する（WinUI 型を参照しない。`net10.0` で作る）
- 具象実装の組み立て（DI 登録）は `WinUI` だけで行う
- v2 では `KotoList.Sync`（同期のファイルの形と合わせ方。`net10.0`）を追加し、`Core` のインターフェースを実装する

---

## 5. データモデル

### 5.1 同期を見越した共通ルール
すべてのエンティティは次の基底を持つ。

```csharp
public abstract class SyncEntity
{
    public Guid Id { get; set; }                 // 連番は使わない（端末間で ID が衝突しないように）
    public DateTimeOffset CreatedAt { get; set; } // UTC
    public DateTimeOffset UpdatedAt { get; set; } // UTC。変更のたびに更新
    public Guid? UpdatedBy { get; set; }          // 最後に変えた端末。この端末で変えたら null（同期の形式 3.12）
    public bool IsDeleted { get; set; }           // 論理削除（削除も同期対象）
    public DateTimeOffset? DeletedAt { get; set; }
}
```
- 現在時刻は `IClock` 経由で取得する（テストのため `DateTimeOffset.Now` を直接使わない）
- 物理削除は「ゴミ箱を空にする」と、同期済みの古い論理削除レコードの掃除だけで行う
- ほかの端末と同じものを別々に作ることがある ID（繰り返しの次の回、To Do から取り込んだリストとタスク）は、元の ID から決まる値（UUID v5）にする（`Domain.DeterministicId`。同期の形式 3.6、3.7）

### 5.2 エンティティ

**TaskList（リスト）**
| プロパティ | 型 | 説明 |
|---|---|---|
| Name | string | リスト名 |
| Emoji / Color | string? | アイコン代わりの絵文字、テーマ色 |
| SortKey | string | 並び順（後述） |
| IsDefault | bool | 既定のリスト（「タスク」） |

**TaskItem（タスク）**
| プロパティ | 型 | 説明 |
|---|---|---|
| ListId | Guid | 所属リスト |
| Title | string | タイトル |
| Note | string? | メモ |
| IsCompleted | bool | 完了 |
| CompletedAt | DateTimeOffset? | 完了日時 |
| StaysInPlace | bool | 完了にしたが、完了済みに移さず、一覧のその場に残しているか（7.2）。完了していないときは常に false |
| IsImportant | bool | 重要フラグ |
| DueDate | DateOnly? | 期限（日付のみ） |
| ReminderAt | DateTimeOffset? | リマインダー日時 |
| Recurrence | RecurrenceRule? | 繰り返し（所有型として保存） |
| MyDayDate | DateOnly? | 「今日の予定」に追加した日。当日と一致する場合のみ表示 |
| SortKey | string | リスト内の並び順 |
| Source / SourceId | string? | 取り込み元（例：`mstodo`）と元の ID（重複取り込み防止） |

**TaskStep（ステップ＝サブタスク）**
| プロパティ | 型 | 説明 |
|---|---|---|
| TaskId | Guid | 親タスク |
| Title | string | タイトル |
| IsCompleted | bool | 完了 |
| SortKey | string | 並び順 |

**RecurrenceRule（値オブジェクト）**
| プロパティ | 型 | 説明 |
|---|---|---|
| Frequency | enum（Daily / Weekly / Monthly / Yearly） | 頻度 |
| Interval | int | 間隔（2 なら隔週など） |
| DaysOfWeek | DaysOfWeek フラグ | 週単位のときの曜日 |

- 繰り返しタスクを完了したら、次回分の新しい TaskItem を作り、元のタスクは完了のまま残す（To Do と同じ挙動）
- 繰り返しは期限を基準に次回の日付を決める。そのため、期限の無いタスクに繰り返しを付けたら今日を期限にし、期限を外したら繰り返しも外す（To Do と同じ挙動）

### 5.3 並び順（SortKey）
- 整数の連番ではなく **文字列の順序キー（LexoRank 方式）** を使う
- 項目を移動しても、移動した 1 件の更新だけで済む → 同期時の衝突が減る
- `Core` に `SortKeyGenerator`（2 つのキーの間のキーを生成）を実装し、単体テストを厚くする
- 並べ替えるときは、画面にまだ出ていないもの（追加したばかりのものなど）も並びに加えてからキーを決め、ほかのキーと重なったら、その手前のキーにする（同じキーになると、並び順がずれるため）
- 前後のキーが同じ、順番が逆などで間に入れられないときは、動かしたものと、そのあとに続く、前のキーより大きくないものだけを付け直す。付け直したものは更新日時も変わり、同期でほかの端末の変更に勝ってしまうので、数を減らす。前のキーの形式が正しくないときだけは、並べたものをすべて付け直す

### 5.4 スマートリスト（保存しない、クエリで算出）
| 名前 | 条件 |
|---|---|
| 今日の予定 | `MyDayDate == 今日` |
| 重要 | `IsImportant` かつ未完了 |
| 予定 | `DueDate != null` かつ未完了 |
| すべて | 未完了すべて |
| 完了済み | `IsCompleted` |

- 日付が変わっても `MyDayDate` は書き換えない。前面に戻ったときと、開いている間の 1 分ごとに日付を比べ、一覧を読み込んだ日と違っていたら、表示中の一覧を読み込み直す（`MainViewModel.RefreshIfDayChangedAsync`）
- 「重要」「予定」「すべて」の「未完了」には、完了にしたが、その場に残しているタスク（`StaysInPlace`。7.2）も含める

---

## 6. 主要インターフェース（KotoList.Core）

```csharp
public interface ITaskListRepository
{
    Task<IReadOnlyList<TaskList>> GetAllAsync(CancellationToken ct = default);
    Task<TaskList?> GetAsync(Guid id, CancellationToken ct = default);
    Task UpsertAsync(TaskList list, CancellationToken ct = default);
    Task SoftDeleteAsync(Guid id, CancellationToken ct = default); // 配下のタスクも論理削除
}

public interface ITaskItemRepository
{
    Task<IReadOnlyList<TaskItem>> GetByListAsync(Guid listId, CancellationToken ct = default);
    Task<IReadOnlyList<TaskItem>> GetSmartListAsync(SmartListKind kind, DateOnly today, CancellationToken ct = default);
    Task<IReadOnlyList<TaskItem>> SearchAsync(string keyword, CancellationToken ct = default);
    Task<TaskItem?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<TaskItem>> GetStayingInPlaceAsync(CancellationToken ct = default); // その場に残しているタスク（7.2）
    Task UpsertAsync(TaskItem item, CancellationToken ct = default);
    Task SoftDeleteAsync(Guid id, CancellationToken ct = default);
}

public interface ITaskStepRepository { /* TaskItem と同様 */ }

public interface IClock
{
    DateTimeOffset UtcNow { get; }
    DateOnly Today { get; } // ローカルタイムゾーン基準
}

public interface IReminderScheduler           // 実装は WinUI 側（Windows 通知）
{
    Task ScheduleAsync(TaskItem item);
    Task CancelAsync(Guid taskId);
    Task RescheduleAllAsync(IEnumerable<TaskItem> items); // 起動時・取り込み後に再登録
}

public interface ITaskImporter                // 実装は Import.MsTodo
{
    Task<ImportPreview> PreviewAsync(CancellationToken ct = default);
    Task<ImportResult> ImportAsync(ImportOptions options, IProgress<ImportProgress>? progress, CancellationToken ct = default);
}

// 同期を使えるかの判定と購入（10.2）。Windows 版は同期が無料なので、常に「購入済み」と答える FreeEntitlementService（Core）を使う。
// 判定と購入の流れ（SyncViewModel）は、iOS 版を C# で作る案のために残したもの（Apple 版は Swift で作ることにしたので、残すかは未決。14 章）。WinUI の StoreEntitlementService は、
// アドオンで売る案の実装を参考に残したもので、使っていない
public interface IEntitlementService
{
    Task<SyncLicenseState> GetSyncLicenseAsync();   // Licensed / NotLicensed / Unknown（確かめられない）
    Task<SyncPurchaseResult> PurchaseSyncAsync();   // ストアの購入の画面を出す
}

// 同期のための読み書き（実装は Data.Local）。削除の記録も扱い、受け取った値を日時を書き換えずに保存する
public interface ISyncRepository
{
    Task<SyncSnapshot> ReadAllAsync(CancellationToken ct = default);
    Task ApplyAsync(IReadOnlyList<TaskList> lists, IReadOnlyList<SyncTaskRecord> tasks, CancellationToken ct = default);
    Task PurgeAsync(IReadOnlyCollection<Guid> listIds, IReadOnlyCollection<Guid> taskIds, CancellationToken ct = default);
}

// 同期（実装は KotoList.Sync の SyncService。1.1.0）。同時に 1 つだけ行い、結果を SyncOutcome で返す
public interface ISyncService
{
    Task<SyncSettings> GetSettingsAsync(CancellationToken ct = default);
    Task EnableAsync(CancellationToken ct = default);               // オンにする（見たことがある ID などを消して、初めての同期として始める）
    Task DisableAsync(CancellationToken ct = default);              // オフにする（端末の中のデータと同期フォルダーのファイルは残す）
    Task UseLocalDataOnNextSyncAsync(CancellationToken ct = default); // バックアップの読み込みのあと（形式の文書 3.8）
    Task<SyncOutcome> SyncAsync(SyncRequest request, CancellationToken ct = default); // 始め方と「消された可能性がある」ものの答えを渡す
}

// 端末の中のデータを変える処理を 1 つずつ行う（実装は TaskService）。同期で受け取った変更を、利用者の変更と重ならないように保存する
public interface ILocalChangeGate
{
    Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken ct = default);
}
```

- ドメインの操作（完了、繰り返しの次回生成、今日の予定への追加など）は `Core` のサービス（例：`TaskService`）にまとめ、ViewModel と MCP サーバーのツールからはサービスを呼ぶ

---

## 7. v1 機能仕様

### 7.1 リスト
- 作成・名前変更・削除・並べ替え（ドラッグ＆ドロップ）
- 既定のリスト「タスク」は削除不可

### 7.2 タスク
- 追加（入力欄で Enter）、タイトル編集、完了／未完了の切り替え
  - 追加したタスクは、リストの末尾に入れ、そこまで一覧をスクロールする（入力欄が一覧の下にあるため。To Do は入力欄が上にあり、上に追加する）。別のリストへ移したタスクも、移した先の末尾に入れる
  - スマートリストで追加したときは、一覧を読み込み直して、並び順の決まり（期限の順など）どおりの位置に出し、そこまでスクロールする
  - 繰り返しのタスクを完了して作る次の回は、完了したタスクがあった場所に入れる。完了と次の回は、1 つのトランザクションで保存する
  - 次の回の日付が、扱える範囲（9999-12-31 まで）を越えるときは、次の回を作らずに完了だけにする
  - 知っている制限：次の回のリマインダーは、期限が進んだ日数を UTC の時刻に足して決める。夏時間のある地域では、切り替わりをまたぐと、知らせる時刻が 1 時間ずれる（日本では起きない）。この決まりは Apple 版と共通のテストケース（`next-occurrence.json`）で決めているので、変えるときは両方を一緒に変える
- 重要フラグ、期限、リマインダー、繰り返し、メモ、ステップ
- 「今日の予定」に追加・削除
- 並べ替え（ドラッグ＆ドロップ）、別のリストへ移動
- 完了済みタスクは折りたたみ表示
  - チェックを入れたタスクは、すぐには完了済みに移さず、その場に残す（データは完了として保存する）。一覧の下の「完了したタスクを片付ける」で、まとめて完了済みに移す
  - 設定「チェックを入れたら、すぐに完了済みに移す」（既定はオフ）をオンにすると、すぐに移す
  - 繰り返しのタスクは、次の回をその場所に作るので、常にすぐに移す
  - その場に残しているかは、タスクの `StaysInPlace` としてデータベースに保存し、同期する（同期の形式 2.3）。「完了したタスクを片付ける」を押すまで、別のリストを開いても、アプリを起動し直しても残る。同期しているときは、ほかの PC でもその場に残り、どちらかの PC で片付けると、両方で完了済みに移る
  - 片付けるのは、すべてのリストのその場に残しているタスク（表示している一覧だけではない）。スマートリストの「完了済み」では残さない（すべて完了済みの側に出す）
  - スマートリストの「重要」「計画済み」「すべて」は、完了したタスクのうち、その場に残しているものだけを読み込む（5.4 の条件に加える）。そのため、並び順のとおりの位置に出る
  - バックアップには含めない。読み込むと、その場に残していたタスクは完了済みに移る
  - 検索結果は未完了のタスクを先に並べるため、残しているタスクは未完了のタスクの一番下に動く
  - 通知の「完了」から完了にしたタスクは、一覧を見ていない操作なので、その場に残さずにすぐ完了済みに移す
- 削除（確認あり）
- 詳細ペインのタイトルとメモは、入力欄からフォーカスが外れたとき（タイトルは Enter でも）と、別のタスクに切り替えたときに保存する
  - ステップのタイトルも、フォーカスが外れたとき（Enter でも）と、別のタスクに切り替えたときに保存する
  - タイトル、メモ、ステップのタイトルは、打つのが止まって 2 秒たったときにも自動で保存する（1.4.2 から）。Windows のシャットダウンやサインアウト、異常終了、停電では、フォーカスが外れたときや閉じる前の保存が働かないため。入力の途中なので、表示している文字は変えず、空のタイトルは保存しない
  - 自動の保存に失敗しても知らせない（入力は残り、フォーカスが外れたときなどにもう一度保存する）。保存している間にフォーカスが外れたときは、失敗を知らせる
  - 操作の失敗を知らせている間は、フォーカスが外れても保存しない（8 章の、操作の失敗の知らせ）。入力は残り、次にフォーカスが外れたとき、別のタスクに切り替えたとき、閉じる前に保存する
  - 保存に失敗したら、入力した内容を（追加に失敗したステップも）アプリを閉じるまで残し、そのタスクを開き直したときに出す。失敗を知らせるダイアログに、残っているタスクのタイトルを書く。タスクが削除されたら、残した入力も捨てる
  - 追加に失敗したステップが 2 つ以上あるときは、1 つずつ順に追加欄へ戻す（前のものを追加し終わったとき、空の追加欄で Enter を押したとき、タスクを開き直したとき、同期などで内容を読み直したとき）
  - 失敗した入力をもう一度保存する前に、同じ所がほかの端末や AI のアプリで変わっていないかを確かめる。変わっていたら上書きせず、詳細ペインの案内（今の内容を出す）で、入力した内容を使うか、今の内容に戻すかを選んでもらう
  - 「今すぐ再起動」とバックアップの読み込みの前には、残っている入力をもう一度保存する。入力した文字の進行中の保存と、ステップの追加は、すべて待つ。タスクの追加も同じように待ち、失敗したものはもう一度追加する。保存できないときと、どちらを使うか選んでいないときは、中止する
  - ウィンドウを閉じるときも、残っている入力を保存してから閉じる（`AppWindow.Closing` でいったん止める）。保存できなければ、閉じないか、保存せずに閉じるかを選んでもらう。保存せずに閉じるときも、閉じる直前にもう一度だけ保存を試す（最大 2 秒）。Enter を押していないタスクとステップの追加欄の文字は、保存しない（追加に失敗して追加欄に戻したタスクとステップは保存する）
  - タスクの追加欄は、Enter を押したらすぐ空にし、追加が終わったら一覧に出す。失敗したら、追加の途中のものがすべて終わったときに、追加欄に戻す（次を入力していたら、そちらを残す）。2 つ以上あるときは Enter を押した順に 1 つずつ戻し、次のものは、前のものを追加し終わったときと、空の追加欄で Enter を押したときに戻す。失敗を知らせるダイアログに、追加できていないタスク（追加の途中も含む）のタイトルを書く
  - 追加に失敗したタスクは、Enter を押したときの追加先（リスト、今日の予定、重要、期限）も残し、閉じる前や再起動の前にもう一度追加するときに使う。利用者がもう一度 Enter を押したときは、そのとき表示しているリストに入れる
  - 追加を待つ間や、もう一度追加するまでに、追加先のリストが削除されていたら、既定のリストに入れる
  - 閉じる前、再起動の前、バックアップの読み込みの前には、入力のほかの進行中の変更（完了、期限、削除など）も、終わるのを待つ（`SaveBeforeExit`）。失敗したものは、もう一度行わない
  - この間は、操作の失敗を知らせるダイアログを出さずに預かる（出したあとに保存できて、終わることがあるため）。入力を保存できなければ、閉じるかを選ぶダイアログか、再起動と読み込みの中止の知らせで伝える。入力のほかの操作に失敗していたら、閉じずに（再起動と読み込みは中止して）知らせる。もう一度閉じると閉じる
  - ほかのプロセスがデータを使い終わるのを待つ時間は、全部合わせて 10 秒まで。過ぎたら、残りは待たずに 1 回ずつ試す（ふだんの操作は、1 つにつき 10 秒まで待つ）
  - 1 秒たっても終わらなければ、「保存しています…」と表示してウィンドウ全体を覆い、終わるまで操作を受け付けない
  - 閉じる前の保存の間に、もう一度起動されるか通知から開かれたら、保存だけして閉じない
  - 入力欄ごとの保存の状態は `SavedText` が持つ
  - 入力が変わったかは、保存するときの形（`InputText`）にそろえてから比べる。タイトル、リスト名、ステップは、改行を空白にして前後の空白を除く。メモは、改行を LF にそろえる（空白と改行だけなら空）。WinUI の入力欄は、表示しただけで改行の種類を変えて返すので、そのまま比べると、開いただけで保存して、ほかの端末の変更を消すため
- 一覧を読んでいる間に、追加や保存などの変更が終わったら、もう一度読む（`TaskService.ChangeVersion`）。変える前の内容を読んで、追加したタスクが出なかったり、詳細ペインを古い内容で開いたりしないため
  - 読み終えたときに、まだ終わっていない変更（ほかのプロセスを待っている期限の変更、並べ替えなど）があれば、終わってからもう一度読む。操作は待たせず、読んだ内容が表示と同じなら一覧を作り直さない。詳細ペインを開いたときも同じ
  - 左側のリストも、読んでいる間に変更が終わったら、もう一度読む。並べ替えを保存する間に読み直して順番が戻っていたら、保存のあとにそろえ直す
  - 同期、MCP、取り込みの変更は、この番号に含まない。終わったあとに、別に読み直す。同期は、受け取った変更を保存したあとで失敗しても（同期フォルダーに書けないなど）読み直す

### 7.3 検索
- タイトル・メモ・ステップを対象にした部分一致検索。半角の英字の大文字と小文字は区別しない（SQLite の `LIKE`。é などのほかの文字は区別する）。MCP の `search_tasks` も同じ

### 7.4 リマインダー通知
- Windows のトースト通知で知らせる。予約トースト（`ScheduledToastNotification`）を使うので、予約は Windows が持ち、アプリが起動していなくても通知が出る
  - 通知の中身は Windows App SDK の `AppNotificationBuilder` で作り、予約だけ `Windows.UI.Notifications` で行う。タグはタスクの ID、グループは `reminder`
  - 予約の時刻にパソコンが止まっていて、5 分以上たってから起動したときは通知が出ない（Windows の仕様）
- 通知はリマインダー用の表示（閉じるまで画面に残る）で、タスクのタイトルを出す
- 通知から次の操作ができる。アプリが起動していなければ、画面を出さずに処理して終了する
  - 「完了にする」：タスクを完了にする
  - 「10 分後に再通知」：リマインダーの日時を今から 10 分後に変える（データの日時も変えるので、アプリを起動し直しても通知が残る）
  - 通知そのものを押す：アプリを開き、そのタスクのリストを選んで詳細ペインに表示する
- 予約し直すとき
  - リマインダーの日時やタイトルを変えたとき、完了・未完了を切り替えたとき、繰り返しの次の回を作ったとき
  - 通常の起動のたびに、これから知らせるリマインダーをすべて予約し直す（予約が消えていても元に戻るように）
- タスクやリストを削除したときと完了にしたときは、予約を取り消し、表示済みの通知も通知センターから消す

### 7.5 To Do からの取り込み（目玉機能）
- 詳細は 9 章

### 7.6 エクスポート／バックアップ
- JSON 形式で全データを書き出し・読み込み（ユーザーの安心材料と、将来の移行手段として）
- 設定画面の「バックアップ」から操作する
- 書き出すもの：論理削除していないリスト、タスク（完了済みを含む）、ステップのすべて。UTF-8 の JSON で、既定のファイル名は `ことリスト-バックアップ-yyyyMMdd.json`（英語環境では `KotoList-backup-yyyyMMdd.json`）
- 形式：`format`（`kotolist-backup`）、`version`（今は 1）、`exportedAt`、`lists`、`tasks`、`steps`。列挙は名前で書く
  - エンティティをそのまま書かず、ファイル用の型（`Core/Backup/BackupDocument.cs`）を通す。形式を変えるときは版を上げ、古い版も読めるようにする
  - 自分より新しい版のファイルは読まない
- 書き出し：リスト、タスク、ステップを 1 つの読み取りのトランザクションで読み、書き出す前に読み込みと同じ検査をする。同じフォルダーの一時ファイルに書き、書き終わってから置き換えるので、失敗しても前のファイルは残る
- 読み込み：今のデータを**バックアップの内容で置き換える**（足し合わせない）。新しいパソコンへの移行と、元の状態への復元のどちらにも使えるように
  - 置き換える前に、書き出した日時と件数を示して確認する
  - 置き換えは 1 つのトランザクションで行い、失敗したら何も変えない
  - 今のデータは論理削除する（同期で削除を伝えるため）。同じ ID のレコードがあれば上書きして復活させる。作成日時はバックアップの値を残す
  - 必要な値が無い、ID が重複している、つながりの切れた（リストの無いタスクなど）ファイルは、壊れているとみなして読まない。既定のリストが複数あれば最初の 1 つだけにする
  - 読み込んだあと、リマインダーの通知を予約し直す

### 7.7 設定
- テーマ（システム／ライト／ダーク）
- 起動時に表示するリスト（削除されていたら「今日の予定」）
- 完了時の効果音 ON/OFF（既定は ON）
- 表示言語（Windows の設定に合わせる／日本語／English）：v2 で最優先で足す（2.3.2）
- 同期（1.1.0）：オン・オフ、最後に同期した日時、「今すぐ同期」（10 章）
- AI 連携（1.3.0）：アドオンの状態と購入、AI のアプリに登録するコマンドと JSON のコピー（10.4）
- データのエクスポート・インポート
- アプリの情報（StoreReleaseKit の決まりの「このアプリについて」「ライセンス情報」「使い方」「リリースノート」「ほかのアプリ」「アプリを評価する」の 6 つのボタン。幅をそろえて 3 つずつ並べ、幅が足りなければ列を減らす）と、プライバシーポリシーへのリンク（本文は `docs/PrivacyPolicy.md` に日本語と英語を書く。英語の画面からは英語の節にリンクする）

### 7.8 キーボード操作
| キー | 動作 |
|---|---|
| Ctrl+N | タスク追加欄にフォーカス |
| Ctrl+L | 新しいリスト |
| Ctrl+F | 検索 |
| Ctrl+D | 選択中のタスクを完了／未完了に切り替え |
| Ctrl+T | 「今日の予定」に追加・削除 |
| Delete | 選択中のタスクを削除（確認あり。入力欄での Delete と区別するため、タスク一覧にフォーカスがあるときだけ） |
| F2 | 選択中のリストの名前を変更（ナビゲーションのリストにフォーカスがあるときだけ。右クリックのメニューからもできる） |

---

## 8. 画面構成

```
┌──────────────┬────────────────────────────┬─────────────────┐
│ NavigationView│ タスク一覧                  │ 詳細ペイン       │
│              │                            │（選択時のみ表示）│
│ ☀ 今日の予定  │ [リスト名]                  │ タイトル         │
│ ★ 重要        │ ○ タスクA        ★         │ ステップ一覧     │
│ 📅 予定       │ ○ タスクB                   │ 今日の予定に追加 │
│ ∞ すべて      │ ▼ 完了済み (3)              │ 期限／リマインダー│
│ ✓ 完了済み    │                            │ 繰り返し         │
│ ─────────── │                            │ メモ             │
│ 📋 タスク     │ ＋ タスクを追加              │ 削除             │
│ 📁 仕事       │                            │                  │
│ ＋ 新しいリスト│                            │                  │
└──────────────┴────────────────────────────┴─────────────────┘
```

- Mica 背景、カスタムタイトルバー（検索ボックスを配置）
- ウィンドウが狭いときは詳細ペインをオーバーレイ表示にし、背景を、後ろの一覧が透けない色にする。表示できる幅が詳細ペインの幅（360）より狭いときは、ペインをその幅まで縮める（縮めないと、一覧の右端も切れる）。検索ボックスの最小の幅（320）も、ウィンドウに合わせて縮める
- 起動したときの大きさは 1200×780（拡大率 100% のとき）。拡大率を掛け、画面の作業領域からはみ出さないように縮める
- 画面のあるアプリは 1 つだけ。もう一度起動したら、動いているほうを手前に出す（`Services/SingleInstance.cs`）。ウィンドウを閉じたら、終わる途中のプロセスに知らせないよう、すぐに登録を外す。MCP サーバー（`kotolist mcp`）は含めない
- 操作の途中で、対象が消えていた、データが使用中、読み書きできないのどれかになったら、一覧を読み直してダイアログで知らせ、そのまま使い続けられるようにする（`OperationError`、`Services/ErrorHandlingSynchronizationContext.cs`）。想定していない例外は、記録して終わる
  - ダイアログを開いている間に起きた失敗は、閉じたあとに、もう一度読み直して知らせる。同じ種類のものは 1 回にまとめる（`OperationErrorNotifier`）
  - ただし、入力の保存の失敗は、閉じたあとには知らせない。入力は残っていて、あとでもう一度保存する
  - 知らせている間は、入力欄からフォーカスが外れても保存を始めない。ダイアログを開くだけでフォーカスが外れるので、保存を始めると、失敗が続く間は、閉じるたびにまた知らせることになるため
- 初回起動時に「To Do から取り込む」への導線を表示する

---

## 9. Microsoft To Do からの取り込み

### 9.1 方式
- Microsoft Graph API（To Do タスク API）で読み取る
- 認証は MSAL（パブリッククライアント、WAM ブローカーを利用）
- Microsoft Entra ID にアプリを登録する（個人の Microsoft アカウントと職場・学校アカウントの両方に対応）
- 必要なスコープ：`Tasks.Read`（読み取りのみ。書き込み権限は要求しない）

### 9.2 対応表
| To Do（Graph） | ことリスト |
|---|---|
| todoTaskList.displayName | TaskList.Name |
| todoTask.title | TaskItem.Title |
| todoTask.body.content | TaskItem.Note（HTML の場合はテキストに変換） |
| todoTask.status == completed | TaskItem.IsCompleted |
| todoTask.importance == high | TaskItem.IsImportant |
| todoTask.dueDateTime | TaskItem.DueDate（タイムゾーンを考慮して日付に変換） |
| todoTask.reminderDateTime | TaskItem.ReminderAt |
| todoTask.recurrence | TaskItem.Recurrence（対応できないパターンは繰り返しなしにして、取り込み結果に警告を出す） |
| checklistItem | TaskStep |
| todoTask.id | TaskItem.SourceId（Source = `mstodo`） |

### 9.3 取り込みの流れ
1. Microsoft アカウントでサインイン
2. プレビュー表示（リスト数・未完了のタスク数、取り込むリストを選択、完了済みを含めるか）
3. 取り込み実行（進捗表示、キャンセル可）
4. 結果表示（成功件数、警告の一覧）

- 同じ `SourceId` が既にあれば上書きかスキップを選べる（再取り込みに対応）
- 「今日の予定」の状態は Graph から取得できない（todoTask に該当するプロパティが無い。v1.0 で確認）。取り込んだタスクは「今日の予定」に入れない
- Graph API のページングとスロットリング（429）に対応する
- **To Do の提供終了後は使えなくなる機能**なので、その時期にはメニューから外せるよう機能フラグで切り替え可能にする（`MsTodoImportSettings.IsEnabled`。off なら設定画面の入口と初回の案内を出さない）

### 9.4 取り込みの規則（実装で決めたこと）
- 入口は設定画面の「Microsoft To Do から取り込む」と、初回起動時に一覧の上に出す案内（閉じるか、取り込むまで出す）
- 取り込み先のリスト
  - To Do の既定のリスト（`wellknownListName` が `defaultList`）は、ことリストの既定のリスト「タスク」に入れる
  - ほかのリストは、初めてなら末尾に新しいリストを作る。リストにも取り込み元（`Source` / `SourceId`）を記録し、次からは同じリストに入れる（名前を変えていても）
- 並び順：To Do と同じく、作成日時の新しいものを上にする。既にあるリストに取り込むときは、末尾に追加する
- 完了済みのタスクは、既定では取り込まない（画面で選べる）
- プレビューでは未完了のタスクだけを読み、完了済みは取り込むときに読む（何千件にもなり、読み込みに時間がかかるため）。Graph には `$filter=status ne 'completed'` などと `$top=100` を指定し、断られたら（400）指定せずに読んで絞り込む
- 読み込みは、最大 4 つのリストを並行して行う。読み込み中は読み込んだ件数を表示する。始める前の画面には、タスクが多いと時間がかかることを書く
- 前に取り込んだタスク（同じ `SourceId`）は、スキップか上書きを選ぶ。上書きでは内容（タイトル、メモ、完了、重要、期限、リマインダー、繰り返し、ステップ）だけを変え、ことリストで変えたリスト・並び順・「今日の予定」はそのままにする。ステップは To Do のもので置き換える
- 作成日時は To Do の値を引き継ぐ
- 保存はリストごとに 1 つのトランザクションで行う。途中で中止・失敗したときは、それまでに保存したリストは残る
- 取り込んだあと（中止・失敗したときも）、リマインダーの通知を予約し直し、画面を読み込み直す
- プレビューで読み込んだ To Do のデータは覚えておき、続けて取り込むときにもう一度読み込まない
- 「前に取り込んだタスク」の件数は、ことリストにある To Do から取り込んだタスクで数える（完了済みはプレビューで読まないため）
- 失敗の理由は、設定不足・サインインの取り消し・サインインの失敗・接続できない・サービスのエラーに分けて表示する。ログには理由と例外の種類、エラーコード（MSAL の ErrorCode、AADSTS 番号、HTTP の状態コード）だけを残す（例外のメッセージにはアカウント名などが入ることがあるため）
- メモの HTML は、段落と改行を改行にしてテキストにする

---

## 10. v2：同期と課金（1.1.0 で出す）

作業の順番は [v2 実装計画書](KotoList-v2-plan.md)、ファイルの形と合わせ方は [同期の形式](sync-format.md) に書く。

### 10.1 同期（2026-12-21 に決定）
- 利用者自身の **OneDrive のフォルダー**（`%OneDrive%\Apps\KotoList\sync\`）にファイルを置いて同期する。開発者のサーバーとアカウントは使わない
  - かんたんルーレットの同期（形式、合わせ方、C# の実装）を流用する
  - 理由：サーバーの運用の費用と手間が無い。Windows では OneDrive のクライアントが同期するので、サインインもトークンも要らない。データが開発者に渡らないので、プライバシーの説明も簡単になる
  - 当初の案だった Supabase（認証＋ PostgreSQL）は見送った
- Windows 版の同期先は、1.1.0 では OneDrive だけ。iCloud Drive は Apple 版の同期の作業（A5）の中で足す（2026-12-23 に決定し、同じ日に実装した。10.3。設定の「同期先」で、同期しない・OneDrive・iCloud Drive から選ぶ。iCloud for Windows から見えるフォルダーは、Apple 版のアプリが先に作る必要があるため）
- 方式：ローカルを主とするオフラインファースト。リスト 1 件、タスク 1 件（ステップを含む）を 1 ファイルにし、`UpdatedAt` の新しいほうを採る（後勝ち）
- 削除は、ファイルを消さずに削除の記録として伝え、90 日で消す
- 処理は `KotoList.Sync`（Windows に依存しない `net10.0`）に置き、ファイルの読み書きは `ISyncFileSystem` の裏に隠す

### 10.2 課金（2026-12-22 に決定）
- **Windows 版は、同期も含めてすべて無料**にする。お金をいただくのは、Apple 版だけにする（10.3）
  - 2026-12-29 に見直し：新しく足す AI 連携のうち、追加・変更だけを買い切りのアドオンにする（10.4）。それまでの機能は、すべて無料のまま変えない
  - 理由：同期まで無料の Microsoft To Do と比べられても、選んでもらいやすくする。利用者と評価を増やすことを先にする。Windows 版に購入の案内、試用期間、返金の扱いが要らなくなり、作りが単純になる
  - Windows 版で無料にした同期を、あとから有料に戻すことはしない（使えていた機能を有料にすると、強い反発を受けるため）
- 判定と購入の仕組みは残す。`SyncViewModel` は、同期をオンにするときと起動したときに `IEntitlementService` で確かめる（購入していなければ購入の案内、ライセンスが無くなったら同期を止める）。Windows 版は常に「購入済み」と答える `FreeEntitlementService` を使うので、案内は出ない。iOS 版を C# で作るなら App Store の実装を足してこの流れを使う予定だったが、Apple 版は Swift で作ることにした（2026-12-22。2.2）ので、Apple 版では使わない。このコードを残すかは未決（14 章）
- 見送った案
  - 2026-12-21 の案：Microsoft Store の買い切りのアドオン（持続型、無期限）で同期を売る。実装は `StoreEntitlementService`（`StoreContext` でアドオンのライセンスを確かめ、`RequestPurchaseAsync` で購入の画面を出す）で、参考に残してある。登録の予定だった内容は [StoreAddOns.md](StoreAddOns.md)
  - 当初の案：サブスクリプション型アドオン。購入をサーバーでアカウントに結びつけ、iOS でも同じプランを売る。サーバーをやめたので見送った

### 10.3 Apple 版（2026-12-22 に着手）
作業の順番と終わりの条件は、Apple 版の非公開のリポジトリ（`SystemAzmax/KotoList-Apple`）の計画書に書く。

- 対応する端末：1.0 で iPhone、iPad、Mac、Apple Watch、Apple TV のすべて（2026-12-22 に決定）。iPad と Mac では、リストの一覧とタスクを並べて表示する
- UI の技術：SwiftUI（2.2）
- 同期の形式：Windows 版と同じ形式（[同期の形式](sync-format.md)）のファイルを、Swift で読み書きする。形式の決まりは、このリポジトリの `sync-format.md` を正とする。食い違いを防ぐため、Windows 版の C# のコードで期待値を出した共通のテストケースを作る（置き場所は Apple 版の着手時に決める）
- 同期先：OneDrive と iCloud Drive を選べるようにする（2026-12-22 に決定）。OneDrive は Microsoft Graph でアプリ専用フォルダーを直接読み書きする（`Files.ReadWrite.AppFolder`。アプリの登録名を `KotoList` にそろえる）。iCloud Drive はアプリの iCloud のコンテナを使う。やり方は StoreReleaseKit の `templates/reference/クラウドのフォルダーで同期する（OneDrive と iCloud Drive）.md` と、かんたんルーレットの Apple 版の作りに従う
- iCloud Drive で Windows 版と同期するには、Windows 版にも iCloud Drive を足す必要がある（かんたんルーレットでは Windows 版に足した）。Apple 版の A5 の中で足すと決め（2026-12-23）、同じ日に実装した。Windows 版と Apple 版の両方向で同期できることも、同じ日に A5-8 で確かめた（結果は Apple 版のリポジトリの手順書 `doc/A5 実機確認の手順.md` の 11.2）。フォルダーの場所は [同期の形式](sync-format.md) の 2 章
- 課金：Apple 版は、試用期間のある有料のアプリにする（2026-12-22 に決定）。App Store では、買ってからダウンロードする有料のアプリに試用期間を付けられないので、アプリ本体は無料で出し、機能を開ける買い切りのアプリ内課金と、0 円の「◯日間の試用」の項目を用意する形を考えている。1 回買えば iPhone、iPad、Mac、Apple TV で使えるようにする（Universal Purchase）。細かい条件（Apple の審査ガイドライン 3.1.1）、試用の日数、価格は Apple 版の着手時に確かめて決める

### 10.4 AI 連携（2026-12-29 に決定。1.3.0 で出す）
- PC の中で動く MCP サーバーを同梱し、AI のアプリからリストとタスクを読み書きできるようにする。設計は [ことリスト MCPサーバーの設計メモ](%E3%81%93%E3%81%A8%E3%83%AA%E3%82%B9%E3%83%88%20MCP%E3%82%B5%E3%83%BC%E3%83%90%E3%83%BC%E3%81%AE%E8%A8%AD%E8%A8%88%E3%83%A1%E3%83%A2.md)
- 読む機能は無料、追加・変更する機能は Microsoft Store の買い切りのアドオン（非消費型、無期限）にする。登録内容は [StoreAddOns.md](StoreAddOns.md)
  - 理由：無料でも便利さが分かり、境目がはっきりする。サーバーの費用が続かないので、サブスクリプションにはしない
  - 新しい機能なので、「無料にした機能を、あとから有料に戻さない」（10.2）とは矛盾しない
- 判定は `IAiToolsEntitlement`（`StoreAiToolsEntitlement`）で行い、同期の `IEntitlementService` とは分ける

---

## 11. 非機能要件

| 項目 | 内容 |
|---|---|
| 起動時間 | 2 秒以内に一覧を表示（タスク 1,000 件時） |
| データ保存先 | `ApplicationData.Current.LocalFolder` の SQLite ファイル |
| DB 移行 | EF Core のマイグレーションで管理。起動時に自動適用。適用するものが無いときは `MigrateAsync` を呼ばない（ロックの行が残っていると終わらないため）。準備に失敗したら、メッセージを出して終わる |
| ローカライズ | 日本語・英語（`.resw`）。表示名は日本語環境で「ことリスト」、それ以外で「KotoList」 |
| アクセシビリティ | キーボードだけで全操作が可能、AutomationProperties を設定（アイコンだけのボタン、中身がアイコンと文字のボタン、一覧、入力欄に読み上げ用の名前を付ける） |
| プライバシー | データを開発者に送らない。To Do 取り込み時のみ Microsoft Graph と通信する。1.1.0 の同期では、利用者の OneDrive のフォルダーにファイルを書く（OneDrive への送信は OneDrive のクライアントが行う）。1.3.0 の AI 連携では、利用者が登録した AI のアプリに PC の中で渡し、アプリからはインターネットに送らない（AI のアプリが AI のサービスに送ることはある） |
| ログ | ローカルにファイル出力（個人情報やタスク本文は記録しない）。`LocalFolder\Logs\kotolist-yyyyMMdd.log` に 1 日 1 ファイルで、7 日分を残す。アプリは Information 以上、ライブラリ（`Microsoft.*`）は Warning 以上を記録する。例外の文に入る利用者のフォルダーのパスは `%USERPROFILE%` に置き換え、利用者が選んだファイルの例外は型と HResult だけを記録する |

---

## 12. テスト方針

- `Core`：ドメインロジック（繰り返しの次回日付計算、SortKey 生成、スマートリストの条件）を重点的にテスト
- `Data.Local`：SQLite のインメモリモードで、リポジトリの動作と論理削除の扱いをテスト
- `ViewModels`：リポジトリとサービスをモックしてテスト
- `Import.MsTodo`：Graph のレスポンス JSON（サンプル）から変換する部分を単体テスト。通信部分はインターフェースで分離する
- 時刻は `IClock` のテスト用実装で固定する

---

## 13. マイルストーン（目安）

| 段階 | 内容 |
|---|---|
| M1 | ソリューションの雛形、データモデル、SQLite 保存、リスト・タスクの基本操作 |
| M2 | 詳細ペイン（ステップ、期限、繰り返し、メモ）、スマートリスト、検索 |
| M3 | リマインダー通知、キーボード操作、設定、エクスポート |
| M4 | To Do 取り込み |
| M5 | 仕上げ（デザイン調整、ローカライズ、ストア掲載情報、プライバシーポリシー）→ v1 公開 |

---

## 14. 未決事項

- [x] Partner Center での名前予約（ことリスト／KotoList）→ 済み。1.0.0 をこの名前で公開した
- [x] アプリアイコンのデザイン → 青緑の角丸の四角に、チェック済みの行が並ぶ白いカード（4 つの候補から選んだ）。`tools/IconGenerator/generate-icons.cs` で描く
- [x] リマインダーの予約方式の検証（アプリ未起動時の通知）→ 予約トーストで、アプリを終了したあとも予約が残り、時刻に通知が届くことを確認した
- [x] Graph API で「今日の予定」の状態が取れるかの確認 → 取れない（todoTask に該当するプロパティが無い）。期限の日付は、実際の To Do のデータで 1 日ずれずに取り込めることを確認した
- [x] v2 の課金方法（ストアのサブスクか独自決済か）→ Microsoft Store のサブスクリプション型アドオン。購入はアカウントに結びつけ、iOS ではアプリ内課金でも売る（10.2）
  - 2026-12-21 に見直し：同期をサーバーでなく OneDrive のフォルダーで行うことにしたので、買い切りのアドオンにした（10.1、10.2）
  - 2026-12-22 に見直し：Windows 版は同期も含めてすべて無料にし、iOS 版を試用期間のある有料のアプリにする（10.2、10.3）
- [x] 将来のモバイル版の UI 技術（MAUI／Uno Platform など）→ Uno Platform。WinUI の XAML と ViewModel をそのまま使えるため（2.2）
  - 2026-12-22 に見直し：Apple 版（iPhone、iPad、Mac、Apple Watch、Apple TV）は SwiftUI で作り、非公開の別のリポジトリに置く（2.2、10.3）
- [ ] 判定と購入の流れのコード（`IEntitlementService`、`SyncViewModel` の購入の案内、`StoreEntitlementService`）を残すか。Apple 版は Swift で作るので、C# のこの流れは使わない（10.2）
- [x] Windows 版に iCloud Drive を足すか、足すならいつか → 足す。Apple 版の同期の作業（A5）の中で、A5-8 の前に行う（2026-12-23 に決定し、同じ日に実装した。10.3）
