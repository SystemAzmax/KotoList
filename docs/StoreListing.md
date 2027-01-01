# ストア掲載情報（Partner Center に入力する内容）

Partner Center の「ストア登録情報」に、言語ごとに入力する。日本語（ja-jp）と英語（en-us）の 2 つを用意する。

- 「To Do」「Microsoft」はアプリ名とアイコンに使わない（設計書 1.2）。説明文で「Microsoft To Do からの取り込みに対応」と書くのはよい
- 字数の上限：説明 10,000 字、製品の機能 1 項目 200 字（20 項目まで）、検索語 1 語 30 字（7 語まで）
- 検索語には、ほかの製品の名前（Microsoft To Do など）を入れない。ストア ポリシー 10.1.3 で禁止されていて、「Microsoft To Do alternative」を入れた申請が 2026-12-25 に認定されなかった

## 共通の設定

| 項目 | 内容 |
|---|---|
| カテゴリ | 仕事効率化（Productivity） |
| プライバシーポリシーの URL | https://github.com/SystemAzmax/KotoList/blob/master/docs/PrivacyPolicy.md |
| Web サイト（プロパティのサポート情報） | https://github.com/SystemAzmax/KotoList/blob/master/docs/UserGuide.md |
| サポートの連絡先 | https://github.com/SystemAzmax/KotoList/issues |
| 発行元の表示名 | あずま屋（日本語と英語で同じ。Partner Center のアカウントの発行元の表示名、Package.appxmanifest の `PublisherDisplayName` と同じにする） |
| 開発元 | SystemAzmax（日本語と英語で同じ。プライバシーポリシーでも「開発者」として書く） |
| 著作権と商標の情報 | © 2026 SystemAzmax（Directory.Build.props の `<Copyright>` と同じ） |
| 価格 | 無料（1.3.0 から、アドオン「AI 連携」がある。登録内容は [StoreAddOns.md](StoreAddOns.md)） |
| 年齢区分（IARC の質問） | ユーザー同士のやり取り・位置情報の共有なし。個人情報は集めない。デジタル商品の購入は、1.3.0 からアドオンがあるので「はい」に変える（1.2.0 までは「いいえ」） |

## 日本語（ja-jp）

### 製品名

ことリスト

### 説明

ことリストは、シンプルで軽いタスク管理アプリです。毎日の「やること」をリストにまとめて、期限やリマインダーで忘れずに片付けられます。

Microsoft To Do からの取り込みに対応しています。Microsoft アカウントでサインインするだけで、To Do のリストとタスク（ステップ、メモ、期限、リマインダー、繰り返しを含む）をまとめて移せます。To Do のデータは読み取るだけで、変更しません。

OneDrive か iCloud Drive を使って、ほかの Windows のパソコンや、iPhone・iPad・Mac のことリストと、リストとタスクをそろえられます（Windows 版は無料）。データはお使いの端末と、あなた自身の OneDrive か iCloud Drive にだけ保存し、開発者には送りません。ことリスト用のアカウントの登録は要らず、広告もありません。

MCP に対応した AI のアプリ（Claude など）とつなぐと、「議事録から、やることをまとめて追加して」「今日の予定を見て、どれから始めるか一緒に考えて」のように頼めます。リストとタスクを読むのは無料で、追加・変更には買い切りのアドオン「AI 連携」が必要です。使えるのは、ことリストを入れたパソコンで動く AI のアプリだけです。AI のアプリは別に用意してください。つないだときは、AI が読んだ内容が、その AI のサービスに送られることがあります。

iPhone・iPad・Mac 版は、App Store で配布している別のアプリです。iCloud Drive で同期するには、先に iPhone・iPad・Mac のことリストで iCloud Drive の同期をオンにしてください。

### 製品の機能

- OneDrive か iCloud Drive を使って、ほかの Windows のパソコンや iPhone・iPad・Mac とリストとタスクを同期（Windows 版は無料。オフラインでも使え、つながったら合わせます）
- Microsoft To Do からリストとタスクをまとめて取り込み
- MCP に対応した AI のアプリから、リストとタスクを読む（無料）、追加・変更する（買い切りのアドオンが必要）
- リストとタスクの作成、並べ替え、別のリストへの移動
- ステップ、メモ、期限、繰り返しの設定
- リマインダーを Windows の通知でお知らせ（アプリを閉じていても届きます）
- 「今日の予定」「重要」「予定」「すべて」「完了済み」でタスクをまとめて表示
- タイトル・メモ・ステップを対象にした検索
- キーボードだけで操作できるショートカット
- ライト／ダークのテーマ、日本語／英語の表示の切り替え
- JSON ファイルへのバックアップと復元
- データはお使いの端末と、あなたの OneDrive か iCloud Drive にだけ保存（AI のアプリとつながない限り、ほかへは送りません）。アカウント登録不要、広告なし

### 検索語

- タスク管理
- ToDo リスト
- やることリスト
- リマインダー
- チェックリスト
- タスクリスト
- 予定

### 新機能

[日本語版のリリースノート](ReleaseNotes_ja.md) の、そのバージョンのコードブロックの中身をそのまま使う。

### 宣伝用の画像（16:9 Super hero art）

「その他のアート資産」の「Windows 10 または Windows 11 と Xbox の画像」に、`artifacts/store-images/ja-JP/super-hero-art.png`（3840 x 2160）を載せる。アプリ名の頭文字「こ」のマークを中央に置いた、日本語のページだけの画像（英語のページには載せない）。元の画像は `tools/StoreImages/super-hero-art-ja.svg` で、作り方は docs/BuildGuide.md の「ストアの宣伝用の画像」にある

- ストアの決まり：PNG で透明な部分を入れない、アプリ名などの文字を入れない、大事なものは中央に置き下の 3 分の 1 には置かない、アプリの画面を写さない
- 「こ」はフォントの文字ではなく、線で描いたマークとして入れている。審査で文字と見なされて断られたときは、この画像を外して出し直す（宣伝用の画像は必須ではない）

## 英語（en-us）

### Product name

KotoList

### Description

KotoList is a simple, lightweight task manager. Keep your to-dos in lists and get them done with due dates and reminders.

KotoList can import from Microsoft To Do. Just sign in with your Microsoft account to bring over your lists and tasks, including steps, notes, due dates, reminders, and repeats. KotoList only reads your To Do data and never changes it.

Keep your lists and tasks the same on your other Windows PCs, and in KotoList on your iPhone, iPad, and Mac, with OneDrive or iCloud Drive. Sync is free in the Windows app. Your data stays on your devices and in your own OneDrive or iCloud Drive, and is never sent to the developer. No KotoList account to create, no ads.

Connect an AI app that supports MCP, such as Claude, and ask things like "Add the action items from these meeting notes" or "Look at My Day and help me decide what to start with". Reading your lists and tasks is free. Adding and changing them needs the AI Tools add-on, a one-time purchase. This works only with AI apps that run on the PC where KotoList is installed, and the AI app is not included. When you connect an AI app, the content it reads may be sent to its AI service.

KotoList for iPhone, iPad, and Mac is a separate app on the App Store. To sync with iCloud Drive, first turn on iCloud Drive sync in KotoList on your iPhone, iPad, or Mac.

### Product features

- Sync your lists and tasks with your other Windows PCs, iPhone, iPad, and Mac through OneDrive or iCloud Drive (free in the Windows app). Works offline and catches up when you're back online
- Import your lists and tasks from Microsoft To Do in one go
- Let AI apps that support MCP read your lists and tasks (free), and add and change them (needs a one-time purchase add-on)
- Create and reorder lists and tasks, and move tasks between lists
- Add steps, notes, due dates, and repeats
- Get reminders as Windows notifications, even when the app is closed
- See your tasks in My Day, Important, Planned, All, and Completed
- Search titles, notes, and steps
- Keyboard shortcuts for everything
- Light and dark themes, and a choice of Japanese or English
- Back up to and restore from a JSON file
- Your data stays on your devices and in your own OneDrive or iCloud Drive, unless you connect an AI app. No account, no ads

### Search terms

- task manager
- to-do list
- reminders
- checklist
- task list
- planner
- productivity

### What's new

[英語版のリリースノート](ReleaseNotes.md) の、そのバージョンのコードブロックの中身をそのまま使う。

## 認定の注意事項（Notes for certification）

審査の担当者に向けて、英語で書く。

> KotoList works fully offline and stores all data locally. No account is required to use the app.
>
> The optional sync feature (Settings > Sync > "Sync to", set to "Don't sync" by default) writes files to the user's own OneDrive folder (%OneDrive%\Apps\KotoList\sync) or to the KotoList folder in the user's own iCloud Drive. The OneDrive app for Windows or iCloud for Windows uploads them. The app does not sign in or call any web service for sync, and no data is sent to the developer. Sync is free.
>
> To test sync, choose "OneDrive" after signing in to the OneDrive app for Windows on the test PC. If OneDrive is not set up, the app shows a message asking the user to install OneDrive and sign in. "iCloud Drive" also needs iCloud for Windows and KotoList on an iPhone, iPad, or Mac, because the Apple version of the app creates the iCloud Drive folder first. Without them, the app shows a message explaining what to set up; this is expected.
>
> The "Import from Microsoft To Do" feature (Settings > Import from Microsoft To Do) signs in with a Microsoft account through Windows (WAM) and reads tasks via Microsoft Graph with the Tasks.Read permission only. Any Microsoft account that uses Microsoft To Do can be used to test it. The app never writes to To Do.
>
> The app has one in-app purchase: the durable add-on "KotoList AI Tools" (Settings > AI tools > "Buy..."). It lets AI apps on the same PC add and change tasks through a local MCP (Model Context Protocol) server. Reading tasks from an AI app is free, and everything else in the app works without the add-on. The app itself does not include or call any AI model or AI service.
>
> To test it, install an AI app that supports local MCP servers, such as Claude Code, and register KotoList with the command shown under Settings > AI tools (claude mcp add --scope user kotolist -- kotolist mcp). Start KotoList once, then ask the AI app to show your KotoList lists. Without the add-on, a request to add a task changes nothing and returns a message that the add-on is needed. The MCP server is KotoList.exe started with the "mcp" argument through the app execution alias kotolist.exe. It uses standard input and output, shows no window, and opens no network port.

## 制限付き機能（Restricted capabilities）

パッケージに `runFullTrust` があるため、「申請オプション」で使う理由を求められる。審査の担当者に向けて英語で書き、500 文字（改行も 1 文字）に収める。下の文は 407 文字（1.2.0 で iCloud Drive を足した。1.1.0 では 391 文字）。承認されると、以後の更新では、権限を加えない限り書き直さなくてよい。

> This is a desktop app (WinUI 3 / .NET 10), not a UWP app. runFullTrust is required to run its desktop executable in the MSIX package. It is a to-do list app that stores data on the user's PC. It only accesses its own app data, JSON files the user chooses for backup and restore, and, if the user turns on sync, its folder in the user's OneDrive or iCloud Drive. It does not require administrator privileges.

## まだ決めていないこと

- ~~スクリーンショット（日本語と英語。1366x768 以上を 1 枚以上。推奨は 4 枚程度）~~ → 済み。日本語と英語で 5 枚ずつ、1366x768 で撮った（`artifacts/store-screenshots/ja-JP` と `en-US`。Git の管理外）。ストアに並べる順は 01-myday（今日の予定）、02-list（リスト）、03-planned（予定）、04-import（To Do の取り込み）、05-dark（ダークテーマ）。1.1.0 で 6 枚にして撮り直した（2026-12-22。Windows サンドボックスで、ストア用のパッケージを使った）。順は 01-myday、02-list、03-planned、04-sync（同期）、05-import（To Do の取り込み）、06-dark（ダークテーマ）。Partner Center では、前の 5 枚を消してから、言語ごとに 6 枚を上げる。1.2.0 では、設定の「同期」の画面が変わったので、04-sync と 05-import だけを撮り直した（2026-12-29）。Partner Center でも、この 2 枚だけを言語ごとに差し替える。1.3.0 では、07-ai-tools（設定の「AI 連携」）を足した（2026-12-29）。Partner Center では、この 1 枚を言語ごとに最後に足す
- ~~アプリアイコンとストアのロゴ（設計書 14 章）~~ → 済み。アプリのアイコンとパッケージ画像は `tools/IconGenerator/generate-icons.cs` で作る（docs/BuildGuide.md）。ストアのロゴには、同じスクリプトで作る 1024px の PNG を使う
- ~~英語の発行元名（今は「あずま屋」。英語のプライバシーポリシーでは仮に「Azumaya」と書いた）~~ → 済み。ほかのアプリ（StoreReleaseKit の「名前と表記」）と同じく、発行元の表示名は日本語と英語とも「あずま屋」、開発元は「SystemAzmax」にした。プライバシーポリシーは、日本語と英語とも「SystemAzmax（開発者）」と書く
