# KotoList Release Notes

English | [日本語](ReleaseNotes_ja.md)

## 1.4.1

```text
Fixes

- Fixed an issue where a task you had just added might not be saved if you closed the window right away.
- Fixed an issue where, while a task was taking time to be added, it could be added twice or the text you typed next could disappear.
- Fixed an issue where, if you had a task with a multi-line note open, changes made to that task on another device or by an AI app could be lost.
- Fixed an issue where the order of tasks might not be saved correctly if you rearranged them right after adding one.
```

## 1.4.0

```text
New features

- App information: In Settings, App information now has "Release notes", "More apps", and "Rate this app". Open them any time to see what changed in each version, find other apps by the developer, or rate this app in the Microsoft Store.

Improvements

- The buttons and drop-down lists in Settings, the search box, and the task list are no longer cut off in a narrow window. The window also has a minimum width now.
- Search no longer distinguishes between uppercase and lowercase English letters.
- Opening KotoList again now brings the open window to the front instead of opening another one.
- The window size at startup now follows your display scale.
- When a task was deleted on another device or your data can't be saved, KotoList now shows a message instead of closing. Text that couldn't be saved stays until you close the app.
- If exporting a backup fails, the previous file with the same name is now kept.

Fixes

- Fixed an issue where selecting "Mark as complete" on a notification closed KotoList if its window was minimized.
- Fixed an issue that could keep KotoList from starting after it was closed partway through startup.
- Fixed an issue that could turn sync off when the sync settings file couldn't be read for a moment.
- Fixed an issue where the task list showed through the task details in a narrow window.
- Fixed an issue where text you were entering in a note or title was lost if you closed the window without leaving the box.
```

## 1.3.0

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

```text
Initial release.
```
