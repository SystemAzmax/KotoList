# ことリスト（KotoList）プライバシーポリシー / Privacy Policy

[日本語](#日本語) | [English](#english)

## 日本語

制定日: 2026 年 12 月 11 日
改定日: 2027 年 1 月 2 日（「アプリの情報」のボタンなどで開くページについて書き足しました）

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
- 動作の記録（ログ）。不具合を調べるためのもので、タスクの内容やアカウントの情報は記録しません。7 日分を残し、古いものから削除します。AI 連携を使ったときは、使われた機能の名前、件数、処理にかかった時間なども記録します

リマインダーの通知には、Windows の通知のしくみを使います。通知の予約は、利用者の PC の Windows が管理します。

Microsoft Store からインストールした場合、これらの情報は、本アプリをアンインストールすると削除されます。

### OneDrive・iCloud Drive での同期

設定の「同期先」で OneDrive か iCloud Drive を選んだとき（バージョン 1.1.0 では「OneDrive で同期する」をオンにしたとき）だけ、本アプリは、ほかの端末とデータをそろえるために、次のように動きます。同期は、はじめはオフです。iCloud Drive は、バージョン 1.2.0 以降で選べます。

- リスト、タスク、ステップ、メモ、期限、リマインダー、繰り返しの設定と、端末の ID を、選んだ同期先のフォルダーの中（OneDrive は `OneDrive\Apps\KotoList\sync`、iCloud Drive は「KotoList」フォルダーの中の `sync`）にファイルとして書きます。設定（テーマや言語など）とログは書きません。
- これらのファイルをクラウドに送るのは、OneDrive では Windows の OneDrive のアプリ（送り先は Microsoft のクラウド）、iCloud Drive では Apple の iCloud for Windows（送り先は Apple のクラウド）です。ファイルは利用者自身の OneDrive か iCloud Drive に保存され、開発者のサーバーなど、ほかの場所には送信しません。本アプリが Microsoft アカウントや Apple アカウントのパスワードを受け取ることもありません。
- 削除したリストやタスクは、ほかの端末に削除を伝えるため、本文を消した記録としてしばらく残し、削除から 90 日たったら消します。
- 同期をやめても、同期先を変えても、本アプリをアンインストールしても、同期フォルダーのファイルは消えません。不要になったら、すべての端末で同期をやめてから、利用者が OneDrive の `Apps\KotoList` フォルダー、または iCloud Drive の「KotoList」フォルダーの中の `sync` フォルダーを削除してください。

### Microsoft To Do からの取り込み

「Microsoft To Do から取り込む」を使ったときは、本アプリは次のようにインターネットに接続します。使わなければ、To Do には接続しません。

- Microsoft アカウントでのサインインは、Windows と Microsoft のサインインのしくみで行います。パスワードを本アプリが受け取ることはありません。
- サインインしたあと、Microsoft Graph を通じて Microsoft To Do のリストとタスクを読み取ります。求める権限は、タスクの読み取り（Tasks.Read）だけです。To Do のデータを変えたり、削除したりすることはありません。
- 読み取ったデータは、利用者の PC の中に保存します（同期がオンのときは、ほかのデータと同じく、利用者の OneDrive か iCloud Drive の同期フォルダーにも書きます）。開発者のサーバーなど、ほかの場所には送信しません。

### AI 連携

利用者が、AI のアプリ（Claude など）に本アプリを登録したときだけ、その AI のアプリは、利用者の PC の中で本アプリのリストとタスクを読んだり、追加・変更したりできます（バージョン 1.3.0 以降。追加・変更には、アドオンの購入が必要です）。登録しなければ、この機能は動きません。

- 本アプリは、AI のアプリから求められた内容（リスト、タスク、ステップ、メモ、期限、リマインダー、繰り返しの設定など）を、同じ PC の中でその AI のアプリに渡します。本アプリが、インターネットを通じて AI のサービスや開発者に送ることはありません。
- **AI のアプリは、受け取った内容を、その AI のサービスを提供する会社に送ることがあります。** 送られた内容の保存や利用（AI の学習に使うかどうかなど）には、その会社の規約とプライバシーポリシーが適用されます。登録する前に、確かめてください。
- AI に知られたくない内容がリストやタスクにあるときは、登録しないか、AI のアプリの確認の画面で許可しないでください。
- やめるときは、AI のアプリから本アプリの登録を消してください。すでに AI のサービスに送られた内容は、本アプリからは消せません。

### アドオンの購入

アドオンの購入と支払いは、Microsoft Store が行います。本アプリと開発者が、クレジットカードの番号などの支払いの情報を受け取ることはありません。
アドオンを購入しているかどうかは、設定の画面を開いたときと、AI のアプリから追加・変更を求められたときに、Windows の Microsoft Store のしくみを使って確かめます。このとき、Windows が Microsoft に接続することがあります。

### 利用者が書き出すファイル

設定の「バックアップ」で「エクスポート」を選んだときに書き出す JSON ファイルは、利用者が選んだ場所に保存されます。
開発者に送信されることはありません。このファイルは、本アプリをアンインストールしても削除されません。

### ボタンで開くページ

設定の画面にある次のボタンやリンクを押すと、Web ブラウザーや Microsoft Store アプリでページを開きます。
押さないかぎり、本アプリがこれらのページを開くことはありません。

- 「使い方」「リリースノート」「プライバシーポリシー」と、「AI 連携」の「使い方ガイドを開く」: GitHub のページ
- 「ほかのアプリ」: 開発者の Web サイト（systemazmax.com）。表示の言語が日本語以外のときは、Microsoft Store の Web ページ
- 「アプリを評価する」: Microsoft Store の評価とレビューの画面

本アプリが、利用者の情報をこれらのページに渡すことはありません。
開いたページでの情報の取り扱いは、それぞれのサイトやサービスの方針に従います。
開発者の Web サイトでは、Google アナリティクスなどのアクセス解析を使っています。

### Microsoft の製品が扱う情報

Windows、Microsoft Store、OneDrive、Microsoft アカウントのサインイン、Microsoft Graph など、Microsoft の製品やサービスが扱う情報は、
[Microsoft のプライバシーに関する声明](https://privacy.microsoft.com/privacystatement) に従って取り扱われます。

### Apple の製品が扱う情報

iCloud for Windows と iCloud Drive など、Apple の製品やサービスが扱う情報は、
[Apple のプライバシーポリシー](https://www.apple.com/jp/legal/privacy/) に従って取り扱われます。

### AI のサービスが扱う情報

利用者が登録した AI のアプリと、その AI のサービスが扱う情報は、それぞれを提供する会社のプライバシーポリシーに従って取り扱われます。

### このプライバシーポリシーの変更

このプライバシーポリシーを変更する場合は、このページで公開します。
本アプリが、利用者の PC と、利用者の OneDrive・iCloud Drive の外にデータを送信するように変わる場合は、その機能を使う前にお知らせします。

### お問い合わせ

本アプリやこのプライバシーポリシーについてのお問い合わせは、
[GitHub Issues](https://github.com/SystemAzmax/KotoList/issues) でお受けします。

---

## English

Effective date: December 11, 2026
Last updated: January 2, 2027 (added the pages opened from buttons such as those under "App information")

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
- Logs of the app's operation, kept to help diagnose problems. Logs do not contain the content of your tasks or any account information. Logs are kept for 7 days and then deleted. When you use AI tools, the logs also include details such as the names of the tools used, the number of items, and how long each operation took

Reminder notifications use Windows notifications. Scheduled reminders are managed by Windows on your PC.

If you installed the app from the Microsoft Store, this information is deleted when you uninstall the app.

### Syncing with OneDrive or iCloud Drive

The app does the following only when you choose OneDrive or iCloud Drive in "Sync to" in Settings (or, in version 1.1.0, turn on "Sync with OneDrive"), to keep your data the same on your devices. Sync is off by default. iCloud Drive is available in version 1.2.0 or later.

- The app writes your lists, tasks, steps, notes, due dates, reminders, repeat settings, and the device ID as files in a folder in the location you choose (`OneDrive\Apps\KotoList\sync` for OneDrive, or `sync` inside the "KotoList" folder for iCloud Drive). It does not write your settings (such as the theme or language) or logs there.
- These files are uploaded by the OneDrive app for Windows (to the Microsoft cloud) or by Apple's iCloud for Windows (to the Apple cloud). The files are stored in your own OneDrive or iCloud Drive and are never sent to the developer's servers or anywhere else. The app never receives the password for your Microsoft account or Apple Account.
- To tell your other devices about deletions, deleted lists and tasks are kept for a while as records with their content removed, and are removed 90 days after deletion.
- The files in the sync folder are not deleted when you turn sync off, change where you sync, or uninstall the app. If you no longer need them, turn sync off on all your devices and then delete the `Apps\KotoList` folder in your OneDrive, or the `sync` folder inside the "KotoList" folder in your iCloud Drive.

### Importing from Microsoft To Do

When you use "Import from Microsoft To Do", the app connects to the internet as follows. It does not connect to To Do unless you use this feature.

- You sign in with your Microsoft account through the sign-in system of Windows and Microsoft. The app never receives your password.
- After you sign in, the app reads your Microsoft To Do lists and tasks through Microsoft Graph. The only permission it requests is to read your tasks (Tasks.Read). It never changes or deletes your To Do data.
- The data it reads is stored on your PC (and, when sync is on, also written to the sync folder in your OneDrive or iCloud Drive, like the rest of your data). It is never sent to the developer's servers or anywhere else.

### AI Tools

Only when you register the app in an AI app (such as Claude), that AI app can read, add, and change your lists and tasks in the app on your PC (version 1.3.0 or later; adding and changing require an add-on purchase). This feature does not run unless you register it.

- The app passes the content that the AI app requests (such as lists, tasks, steps, notes, due dates, reminders, and repeat settings) to that AI app within the same PC. The app itself does not send this content over the internet to an AI service or to the developer.
- **The AI app may send the content it receives to the company that provides its AI service.** How that company stores and uses the content (including whether it is used to train AI) is governed by that company's terms and privacy policy. Please check them before you register the app.
- If your lists or tasks contain anything you do not want the AI to see, do not register the app, or do not allow the request when the AI app asks for confirmation.
- To stop, remove the app from your AI app. The app cannot delete content that has already been sent to an AI service.

### Buying an Add-On

Purchases and payments for add-ons are handled by the Microsoft Store. The app and the developer never receive payment information such as credit card numbers.
The app checks whether you have the add-on through the Microsoft Store features of Windows when you open Settings and when an AI app asks to add or change something. Windows may connect to Microsoft to do this.

### Files You Export

When you choose "Export" under "Backup" in Settings, the JSON file is saved to the location you choose.
It is never sent to the developer. This file is not deleted when you uninstall the app.

### Pages Opened from the App

The following buttons and links in Settings open a page in your web browser or the Microsoft Store app.
The app never opens these pages unless you select one of them.

- "User guide", "Release notes", "Privacy policy", and "Open the user guide" under "AI tools": pages on GitHub
- "More apps": a Microsoft Store web page, or the developer's website (systemazmax.com) if the display language is Japanese
- "Rate this app": the ratings and reviews page in the Microsoft Store

The app does not pass user information to these pages.
Information on the pages you open is handled in accordance with the policies of each site or service.
The developer's website uses analytics services such as Google Analytics.

### Information Handled by Microsoft Products

Information handled by Microsoft products and services, such as Windows, the Microsoft Store, OneDrive,
Microsoft account sign-in, and Microsoft Graph, is handled in accordance with the
[Microsoft Privacy Statement](https://privacy.microsoft.com/privacystatement).

### Information Handled by Apple Products

Information handled by Apple products and services, such as iCloud for Windows and iCloud Drive, is handled in accordance with the
[Apple Privacy Policy](https://www.apple.com/legal/privacy/).

### Information Handled by AI Services

Information handled by the AI apps you register, and by their AI services, is handled in accordance with the privacy policies of the companies that provide them.

### Changes to This Privacy Policy

If we change this privacy policy, we will publish the changes on this page.
If the app ever starts sending data anywhere other than your PC and your own OneDrive or iCloud Drive, we will let you know before you use that feature.

### Contact

For questions about the app or this privacy policy, please use
[GitHub Issues](https://github.com/SystemAzmax/KotoList/issues).
