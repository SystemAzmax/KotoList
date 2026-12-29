# リリースノート / Release notes

Microsoft Store の「このバージョンの新機能」（listingData の `ReleaseNotes`、1,500 文字まで）に入れる文面を、バージョンごとに残す。新しいバージョンを上に足す。各言語のコードブロックの中身を、そのまま貼り付ける。

## 1.3.0

アドオン「AI 連携」（[StoreAddOns.md](StoreAddOns.md)）は、2026-12-30 に公開された。

### 日本語（ja-jp）

```text
【新機能】
・AI 連携：Claude など、MCP に対応した AI のアプリから、ことリストのリストとタスクを使えるようになりました。「今日の予定を見せて」「議事録から、やることをまとめて追加して」のように頼めます。
　- リストとタスクを読む、検索する：無料
　- タスクとリストを追加・変更する、完了にする：買い切りのアドオン「AI 連携」が必要です

【改善】
・タスクを完了にしても、表示済みのリマインダーの通知が通知センターに残ることがあったのを直しました。

【AI 連携を使うには】
設定の「AI 連携」で登録用のコマンドか JSON をコピーして、AI のアプリに登録します。Claude Desktop では、拡張機能のファイルを入れます。くわしい手順は、設定の「使い方ガイドを開く」から見られます。
使えるのは、ことリストを入れたパソコンで動く AI のアプリだけです。登録しなければ、何も動きません。AI が読んだ内容は、その AI のサービスに送られることがあります。

これまでの機能は、同期も含めて、これからも無料で使えます。
```

### English (en-us)

```text
New features
- AI tools: Use your KotoList lists and tasks from AI apps that support MCP, such as Claude. Ask things like "Show me My Day" or "Add the action items from these meeting notes".
  - Read and search lists and tasks: free
  - Add, change, and complete tasks, and add and rename lists: needs the AI Tools add-on (one-time purchase)

Improvements
- Fixed an issue where a reminder notification could stay in the notification center after you completed the task.

To use AI tools
Under "AI tools" in Settings, copy the command or JSON and register KotoList in your AI app. For Claude Desktop, install the extension file instead. For the steps, select "Open the user guide" there.
This works only with AI apps that run on the PC where KotoList is installed. Nothing runs unless you register an app. Content that the AI reads may be sent to its AI service.

Everything you already use, including sync, is still free.
```

## 1.2.0

iPhone・iPad・Mac のことリストが App Store に出てから公開する（iCloud Drive の同期は、先に Apple 版でオンにする必要があるため）。

### 日本語（ja-jp）

```text
【新機能】
・iCloud Drive を使って、iPhone・iPad・Mac のことリストとリストとタスクを同期できるようになりました（Windows 版は無料）。OneDrive での同期も、これまでどおり使えます。
・設定の「同期」のスイッチを、「同期先」（同期しない・OneDrive・iCloud Drive）の選択に変えました。今 OneDrive で同期している場合は、そのまま続きます。

【改善】
・アプリを開いたまま日付が変わったときに、「今日の予定」と、期限の「今日」「明日」の表示が新しい日付に変わるようにしました。

【iCloud Drive で同期するには】
パソコンに iCloud for Windows を入れ、iPhone・iPad・Mac と同じ Apple アカウントでサインインして、iCloud Drive をオンにします。先に iPhone・iPad・Mac のことリストで iCloud Drive の同期をオンにしてから、Windows の設定の「同期先」で「iCloud Drive」を選んでください。すべての端末で同じ同期先を選んでください。

iPhone・iPad・Mac 版は、App Store で配布している別のアプリです。
```

### English (en-us)

```text
New features
- Sync your lists and tasks with KotoList on your iPhone, iPad, and Mac through iCloud Drive (free in the Windows app). Syncing with OneDrive still works as before.
- The sync switch in Settings is now a "Sync to" choice: Don't sync, OneDrive, or iCloud Drive. If you already sync with OneDrive, it keeps working.

Improvements
- If the date changes while the app is open, My Day and the "Today" and "Tomorrow" due dates now update.

To sync with iCloud Drive
On your PC, install iCloud for Windows, sign in with the same Apple Account as your iPhone, iPad, or Mac, and turn on iCloud Drive. First turn on iCloud Drive sync in KotoList on your iPhone, iPad, or Mac, then choose "iCloud Drive" under "Sync to" in Settings on Windows. Choose the same option on all your devices.

KotoList for iPhone, iPad, and Mac is a separate app on the App Store.
```

## 1.1.0

### 日本語（ja-jp）

```text
【新機能】
・OneDrive を使って、ほかの Windows のパソコンとリストとタスクを同期できるようになりました（無料）。設定の「同期」で「OneDrive で同期する」をオンにすると始まります。データはあなたの OneDrive に保存され、開発者には送られません。
・表示の言語（Windows の設定に合わせる・日本語・English）を、設定で選べるようになりました。

【改善】
・チェックを入れたタスクは、すぐに移さず、その場に残るようにしました。一覧の下の「完了したタスクを片付ける」を押すと「完了済み」に移ります。設定で、これまでどおりすぐに移すこともできます。
・追加したタスクと、別のリストへ移したタスクは、リストの末尾に入るようにしました。繰り返しのタスクを完了したときは、次の回が同じ場所に入ります。
・通知の時刻を 1 分単位で選べるようにしました。
・設定画面のボタンの幅をそろえました。

【同期を始めるには】
それぞれのパソコンで、Windows の OneDrive に同じ Microsoft アカウントでサインインしてから、「OneDrive で同期する」をオンにしてください。2 台目のパソコンにもリストやタスクがあるときは、合わせ方を選べます。
```

### English (en-us)

```text
New features
- Sync your lists and tasks with your other Windows PCs through OneDrive, for free. Turn on "Sync with OneDrive" under "Sync" in Settings to start. Your data is stored in your own OneDrive and is never sent to the developer.
- Choose the display language (Use Windows setting, 日本語, or English) in Settings.

Improvements
- Checked tasks now stay where they are. Select "Clear completed tasks" below the list to move them to "Completed". You can still have them move right away in Settings.
- New tasks and tasks moved from another list now go to the bottom of the list. When you complete a repeating task, the next one takes its place.
- You can now set the reminder time to the minute.
- The buttons in Settings now have the same width.

To start syncing
On each PC, sign in to OneDrive for Windows with the same Microsoft account, then turn on "Sync with OneDrive". If your second PC also has lists or tasks, you can choose how to combine them.
```

## 1.0.0

最初の公開。/ Initial release.
