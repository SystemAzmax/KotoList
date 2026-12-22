# ことリスト（KotoList）プライバシーポリシー / Privacy Policy

[日本語](#日本語) | [English](#english)

## 日本語

制定日: 2026 年 12 月 11 日
改定日: 2026 年 12 月 22 日（バージョン 1.1.0 の OneDrive での同期について書き足しました）

SystemAzmax（以下「開発者」）は、Windows 用アプリ「ことリスト」（英語名: KotoList、以下「本アプリ」）における
利用者の情報の取り扱いについて、次のとおり定めます。

### 収集する情報

本アプリは、利用者の個人情報を収集しません。
本アプリには、利用者の情報を開発者に送信する機能はありません。開発者はサーバーを持たず、利用者のデータを受け取ったり、見たりすることはできません。
広告の表示や、利用状況の収集（アクセス解析など）も行いません。

### PC に保存する情報

本アプリは、動作に必要な次の情報を、利用者の PC の中（本アプリ用のフォルダー）に保存します。
これらが開発者に送信されることはありません。

- 利用者が作ったリスト、タスク、ステップ、メモ、期限、リマインダー、繰り返しの設定
- 設定（テーマ、表示の言語、起動時に表示するリスト、効果音のオン・オフなど）
- 同期の状態（同期のオン・オフ、最後に同期した日時、本アプリが作った端末の ID など）。端末の ID は、どの PC で変えたかを見分けるために本アプリが作るランダムな値で、PC の名前やハードウェアの情報は含みません
- 動作の記録（ログ）。不具合を調べるためのもので、タスクの内容やアカウントの情報は記録しません。7 日分を残し、古いものから削除します

リマインダーの通知には、Windows の通知のしくみを使います。通知の予約は、利用者の PC の Windows が管理します。

Microsoft Store からインストールした場合、これらの情報は、本アプリをアンインストールすると削除されます。

### OneDrive での同期

設定の「OneDrive で同期する」をオンにしたときだけ、本アプリは、ほかの PC とデータをそろえるために、次のように動きます。同期は、はじめはオフです。

- リスト、タスク、ステップ、メモ、期限、リマインダー、繰り返しの設定と、端末の ID を、利用者の OneDrive のフォルダーの中（`OneDrive\Apps\KotoList\sync`）にファイルとして書きます。設定（テーマや言語など）とログは書きません。
- これらのファイルを Microsoft のクラウドに送るのは、Windows の OneDrive のアプリです。ファイルは利用者自身の OneDrive に保存され、開発者のサーバーなど、ほかの場所には送信しません。本アプリが Microsoft アカウントのパスワードを受け取ることもありません。
- 削除したリストやタスクは、ほかの PC に削除を伝えるため、本文を消した記録としてしばらく残し、削除から 90 日たったら消します。
- 同期をオフにしても、本アプリをアンインストールしても、同期フォルダーのファイルは消えません。不要になったら、すべての PC で同期をオフにしてから、利用者が OneDrive の `Apps\KotoList` フォルダーを削除してください。

### Microsoft To Do からの取り込み

「Microsoft To Do から取り込む」を使ったときだけ、本アプリは次のようにインターネットに接続します。

- Microsoft アカウントでのサインインは、Windows と Microsoft のサインインのしくみで行います。パスワードを本アプリが受け取ることはありません。
- サインインしたあと、Microsoft Graph を通じて Microsoft To Do のリストとタスクを読み取ります。求める権限は、タスクの読み取り（Tasks.Read）だけです。To Do のデータを変えたり、削除したりすることはありません。
- 読み取ったデータは、利用者の PC の中に保存します（同期がオンのときは、ほかのデータと同じく、利用者の OneDrive の同期フォルダーにも書きます）。開発者のサーバーなど、ほかの場所には送信しません。

### 利用者が書き出すファイル

設定の「バックアップ」で「エクスポート」を選んだときに書き出す JSON ファイルは、利用者が選んだ場所に保存されます。
開発者に送信されることはありません。このファイルは、本アプリをアンインストールしても削除されません。

### Microsoft の製品が扱う情報

Windows、Microsoft Store、OneDrive、Microsoft アカウントのサインイン、Microsoft Graph など、Microsoft の製品やサービスが扱う情報は、
[Microsoft のプライバシーに関する声明](https://privacy.microsoft.com/privacystatement) に従って取り扱われます。

### このプライバシーポリシーの変更

このプライバシーポリシーを変更する場合は、このページで公開します。
本アプリが、利用者の PC と利用者の OneDrive の外にデータを送信するように変わる場合は、その機能を使う前にお知らせします。

### お問い合わせ

本アプリやこのプライバシーポリシーについてのお問い合わせは、
[GitHub Issues](https://github.com/SystemAzmax/KotoList/issues) でお受けします。

---

## English

Effective date: December 11, 2026
Last updated: December 22, 2026 (added syncing with OneDrive in version 1.1.0)

This privacy policy describes how SystemAzmax (the "developer") handles user information
in KotoList (Japanese name: ことリスト; the "app"), an app for Windows.

### Information We Collect

The app does not collect personal information.
The app has no feature that sends user information to the developer. The developer runs no servers and cannot receive or see your data.
The app does not show ads or collect usage data (such as analytics).

### Information Stored on Your PC

The app stores the following information on your PC, in the app's own folder, so that it can work.
This information is never sent to the developer.

- The lists, tasks, steps, notes, due dates, reminders, and repeat settings you create
- Settings, such as the theme, the display language, the list to show at startup, and whether to play a sound
- Sync status, such as whether sync is on, when the app last synced, and a device ID created by the app. The device ID is a random value that the app uses to tell which PC made a change. It does not contain your PC's name or any hardware information
- Logs of the app's operation, kept to help diagnose problems. Logs do not contain the content of your tasks or any account information. Logs are kept for 7 days and then deleted

Reminder notifications use Windows notifications. Scheduled reminders are managed by Windows on your PC.

If you installed the app from the Microsoft Store, this information is deleted when you uninstall the app.

### Syncing with OneDrive

The app does the following only when you turn on "Sync with OneDrive" in Settings, to keep your data the same on your PCs. Sync is off by default.

- The app writes your lists, tasks, steps, notes, due dates, reminders, repeat settings, and the device ID as files in a folder in your OneDrive (`OneDrive\Apps\KotoList\sync`). It does not write your settings (such as the theme or language) or logs there.
- The OneDrive app for Windows uploads these files to the Microsoft cloud. The files are stored in your own OneDrive and are never sent to the developer's servers or anywhere else. The app never receives your Microsoft account password.
- To tell your other PCs about deletions, deleted lists and tasks are kept for a while as records with their content removed, and are removed 90 days after deletion.
- The files in the sync folder are not deleted when you turn sync off or uninstall the app. If you no longer need them, turn sync off on all your PCs and then delete the `Apps\KotoList` folder in your OneDrive.

### Importing from Microsoft To Do

The app connects to the internet only when you use "Import from Microsoft To Do":

- You sign in with your Microsoft account through the sign-in system of Windows and Microsoft. The app never receives your password.
- After you sign in, the app reads your Microsoft To Do lists and tasks through Microsoft Graph. The only permission it requests is to read your tasks (Tasks.Read). It never changes or deletes your To Do data.
- The data it reads is stored on your PC (and, when sync is on, also written to the sync folder in your OneDrive, like the rest of your data). It is never sent to the developer's servers or anywhere else.

### Files You Export

When you choose "Export" under "Backup" in Settings, the JSON file is saved to the location you choose.
It is never sent to the developer. This file is not deleted when you uninstall the app.

### Information Handled by Microsoft Products

Information handled by Microsoft products and services, such as Windows, the Microsoft Store, OneDrive,
Microsoft account sign-in, and Microsoft Graph, is handled in accordance with the
[Microsoft Privacy Statement](https://privacy.microsoft.com/privacystatement).

### Changes to This Privacy Policy

If we change this privacy policy, we will publish the changes on this page.
If the app ever starts sending data anywhere other than your PC and your own OneDrive, we will let you know before you use that feature.

### Contact

For questions about the app or this privacy policy, please use
[GitHub Issues](https://github.com/SystemAzmax/KotoList/issues).
