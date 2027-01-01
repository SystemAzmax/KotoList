# KotoList User Guide

English | [日本語](UserGuide_ja.md)

KotoList is a simple, lightweight task manager. Keep your to-dos in lists, and use due dates and reminders so nothing slips through.
You can bring over all your lists and tasks from Microsoft To Do at once.
You can also keep your lists and tasks the same on your other devices by using OneDrive or iCloud Drive (free).
AI apps such as Claude can also read, add and change your lists and tasks (adding and changing need an add-on, sold as a one-time purchase).

- [1. Getting started](#1-getting-started)
- [2. Screens and actions](#2-screens-and-actions)
- [3. Troubleshooting](#3-troubleshooting)
- [4. Uninstalling](#4-uninstalling)
- [Contact](#contact)

## 1. Getting started

### Start the app

Start "KotoList" from the Start menu.
Your lists are on the left and your tasks are in the middle. The app opens to "My Day" the first time.

### Import from Microsoft To Do

If you used Microsoft To Do, you can bring over all your lists and tasks at once. KotoList only reads your To Do data and never changes it.

1. Select "Import" on the "Coming from Microsoft To Do?" bar above your tasks.
   If you closed the bar, open "Settings" at the bottom left and select "Import..." under "Import from Microsoft To Do".
2. Select "Sign in and load", and sign in with the Microsoft account you use for To Do.
3. Choose the lists to import. To bring over completed tasks too, turn on "Include completed tasks".
4. Select "Import". When it's done, the number of imported tasks is shown.

- Tasks in your default To Do list ("Tasks") go into the "Tasks" list in KotoList. Other lists become new lists with the same names.
- Steps, notes, due dates, reminders, repeat settings and importance are imported too. Whether a task is in "My Day" can't be read from To Do, so it isn't imported.
- You can import as many times as you like. If tasks were imported before, you can choose "Skip them" or "Update them with the To Do content".

### Add your first task

1. On the left, select the list for the task (for example, "Tasks").
2. Type the task name in "Add a task" at the bottom, then press Enter.

## 2. Screens and actions

### Lists

| Item | Description |
| --- | --- |
| My Day | Tasks you plan to do today. Add a task with "Add to My Day" in the task details. The list is cleared when the date changes |
| Important | Open tasks marked as important (☆) |
| Planned | Open tasks with a due date |
| All | All open tasks |
| Completed | Tasks you have completed |
| New list | Creates a new list |
| Rename list | Right-click a list and select "Rename list", or select the list and press F2. You can rename the default list "Tasks" too |
| Reorder lists | Drag a list and drop it on another list to move it to that list's position |
| Delete list | Right-click a list and select "Delete list". All tasks in the list are deleted too. The default list "Tasks" can't be deleted |

### Tasks

| Action | Description |
| --- | --- |
| Complete a task | Select the circle to the left of the task. The task stays where it is. Select "Clear completed tasks" below the list to group completed tasks under "Completed". You can also have them move right away in Settings. Repeating tasks move right away because the next one is created |
| Delete all completed tasks | Expand "Completed" at the bottom of the list and select "Delete all completed tasks". All completed tasks shown are deleted (in the "Completed" list, completed tasks from all lists). After you confirm, it can't be undone |
| Mark as important | Select the ☆ to the right of the task |
| Reorder tasks | Drag a task and drop it where you want it. This works in your own lists (such as "Tasks"). Tasks can't be reordered in the five lists at the top, such as "My Day", or in search results |
| Move to another list | Drag a task onto a list on the left, or right-click the task and choose a list under "Move to list". The task goes to the bottom of that list |
| Open the details | Select a task to open its details on the right. Select "Close" to close them |
| Search | Type in "Search" at the top and press Enter to search task titles, notes and steps. Uppercase and lowercase English letters are treated as the same. Clear the search box to return to the list |

### Task details

| Item | Description |
| --- | --- |
| Task name | Select it to rename the task. Press Enter or select somewhere else to save |
| Add step | Breaks the task into smaller steps. Steps can be completed too |
| Add to My Day | Adds the task to "My Day". When it's already there, this shows "Remove from My Day" |
| Add due date | Sets the due date: "Today", "Tomorrow", "Next week", or a date on the calendar. "Remove due date" clears it |
| Remind me | Choose the "Date" and "Time" and select "Set" to get a Windows notification at that time. "Remove reminder" clears it |
| Repeat | Choose "Daily", "Weekdays", "Weekly", "Monthly", "Yearly", or set the interval with "Custom...". When you complete the task, the next one is created |
| Add note | Writes a note for the task. Select somewhere else to save |
| Delete task | Deletes the task. After you confirm, it can't be undone |

### Notifications

When a reminder is due, KotoList shows a Windows notification, even if the app is closed.

| Action | Description |
| --- | --- |
| Mark as complete | Completes the task |
| Remind me in 10 minutes | Reminds you again in 10 minutes |
| Select the notification itself | Opens KotoList and shows the task details |

### Keyboard shortcuts

| Keys | Action |
| --- | --- |
| Ctrl + N | Moves to "Add a task" |
| Ctrl + L | Creates a new list |
| Ctrl + F | Moves to "Search" |
| Ctrl + D | Marks the selected task as complete or not complete |
| Ctrl + T | Adds the selected task to "My Day" or removes it |
| Delete | Deletes the selected task (when the task list has focus) |
| F2 | Renames the selected list (when the lists on the left have focus) |

### Settings

Open "Settings" at the bottom left.

| Item | Description |
| --- | --- |
| Theme | Choose "Use Windows setting", "Light" or "Dark". The default is "Use Windows setting" |
| Display language | Choose "Use Windows setting", "日本語" (Japanese) or "English". The default is "Use Windows setting", which shows the app in Japanese if Windows is in Japanese and in English otherwise. After you change it, select "Restart now" to switch. The app name shown in places such as the Start menu stays in the Windows display language |
| List to show at startup | The list that opens when you start KotoList. The default is "My Day" |
| Sound | Turns "Play a sound when a task is completed" on or off. The default is on |
| Completed tasks | Turn on "Move tasks to Completed as soon as they are checked" to move completed tasks to "Completed" right away. The default is off: they stay where they are until you select "Clear completed tasks" |
| Sync | Keeps your lists and tasks the same on your other devices by using OneDrive or iCloud Drive (see [Sync with your other devices](#sync-with-your-other-devices)) |
| AI tools | Lets you register KotoList in AI apps and buy the add-on (see [AI tools](#ai-tools)) |
| Import from Microsoft To Do | Imports your lists and tasks from To Do (see [Import from Microsoft To Do](#import-from-microsoft-to-do)) |
| Backup | Exports all your lists and tasks to a file, or restores them from an exported file (see [Backup](#backup)) |
| Privacy policy | Opens the privacy policy in your web browser |

### Backup

Export all your lists and tasks to a JSON file so you can restore them on another PC or after reinstalling the app.

- Select "Export..." and choose where to save the file. Completed tasks are included.
- Select "Import..." and choose an exported file. **All** your current lists and tasks are replaced with the file's content (they aren't merged). This can't be undone, so export your current data first if you need it.
- If sync is on when you import, the lists and tasks on your other synced devices are also replaced with the file's content.

### Sync with your other devices

Keep your lists and tasks the same on your other devices by using a folder in OneDrive or iCloud Drive. Sync is free in the Windows version.
Your data is stored in your own OneDrive or iCloud Drive and is never sent to the developer.

Choose one of the following in "Sync to" under "Settings" > "Sync". **Choose the same option on all your devices.**

| Sync to | Before you start |
| --- | --- |
| OneDrive | On each PC, sign in to the OneDrive app for Windows with **the same Microsoft account** |
| iCloud Drive (version 1.2.0 or later) | On your PC, install iCloud for Windows (from the Microsoft Store), sign in with **the same Apple Account** as your iPhone, iPad, or Mac, and turn on iCloud Drive. Then **turn on iCloud Drive sync in KotoList on your iPhone, iPad, or Mac first** |

In version 1.1.0, you see a "Sync with OneDrive" switch instead of "Sync to".

The steps below are for two PCs using OneDrive. The steps for iCloud Drive are the same, except that you choose "iCloud Drive" in "Sync to".

#### Start on your first PC

1. Open "Settings" and choose "OneDrive" in "Sync to" under "Sync".
2. When "Synced." appears, sync has started. The location of the sync folder (`…\OneDrive\Apps\KotoList\sync`) is shown too.

#### Start on your second PC

1. On your first PC, wait until the OneDrive icon on the taskbar shows that it's up to date.
2. On your second PC, choose "OneDrive" in "Sync to".
   - If the second PC is new to KotoList (only the default list "Tasks" and no tasks), the lists and tasks from your first PC arrive right away. The "Tasks" lists are combined into one.
   - If the second PC also has lists or tasks, "Start syncing" opens. Choose one of the following and select "Start syncing".

| Choice | Description |
| --- | --- |
| Combine both | Keeps the lists and tasks from both. If the same task was changed in both places, the later change is kept |
| Use the data in the sync folder | Removes the lists and tasks on this PC and makes it the same as your other devices |
| Use the data on this PC | Removes the lists and tasks on your other devices and makes them the same as this PC |

- If you choose an option that removes data, you're asked to confirm. This can't be undone, so export a backup first if you need it.
- Select "Later" to wait without starting sync. Select "Sync now" to choose again.

#### When the app syncs

The app syncs:

- When you start KotoList
- When you bring the window back to the front
- 2 seconds after you change a list or task
- Every minute while the window is in front
- When you select "Sync now" in "Settings"

Changes made on another device appear at the next sync after OneDrive or iCloud Drive delivers the files. This can take a few minutes.

#### What is synced

- Lists, tasks, steps, notes, due dates, reminders, repeat settings, importance, "My Day" and whether tasks are completed are synced. Completed tasks that stay where they are also stay where they are on your other devices. When you select "Clear completed tasks", they move to "Completed" on your other devices too.
- Settings such as the theme and display language aren't synced. You set them on each device.
- You can use the app while you're offline. Your changes reach your other devices at the next sync after you're back online.
- If the same task is changed on two devices, the later change is kept.

#### Change where you sync

- Choose another option in "Sync to". The lists and tasks on this PC and the files in the previous sync folder are kept.
- If the new location also has data, "Start syncing" opens.
- Choose the same option on your other devices too.

#### Stop syncing

- Choose "Don't sync" in "Sync to". The lists and tasks on this PC and the files in the sync folder are kept.
- If you don't need the files in the sync folder either, turn off sync on all your devices, then delete the `Apps\KotoList` folder in your OneDrive, or the `sync` folder inside the "KotoList" folder in your iCloud Drive.

### AI tools

Let AI apps such as Claude read, add and change your KotoList lists and tasks (version 1.3.0 or later).
For example, you can ask "Add the action items from these meeting notes" or "Look at My Day and help me decide what to start with".

- This works with AI apps that support MCP and run on the PC where KotoList is installed. MCP (Model Context Protocol) is a way for AI apps to use other programs. You can't use it from AI on your phone or in a web browser.
- Only AI apps you register can use it. Nothing runs unless you register one.
- Start KotoList once before you use it. After that, it works even when KotoList is closed.
- **The lists and tasks that the AI reads may be sent to that app's AI service.** Check the settings and terms of the AI app to see how that content is handled.

#### What's free and what needs the add-on

| What you can do | What you need |
| --- | --- |
| Read and search lists and tasks | Free |
| Add tasks and lists, change them, and complete tasks | The AI Tools add-on (one-time purchase) |

To buy the add-on, select "Buy..." under "Settings" > "AI tools". You can check the price on the Microsoft Store purchase screen.
Everything else in KotoList, including sync, is still free.

#### Register KotoList in your AI app

Register KotoList in each AI app you want to use. You can copy the command and the JSON under "Settings" > "AI tools".

**Claude Code**

1. Under "Settings" > "AI tools", select "Copy command".
2. Paste it into PowerShell or Command Prompt, and run it.

   ```
   claude mcp add --scope user kotolist -- kotolist mcp
   ```

3. If Claude Code is open, close it and open it again.
4. In Claude Code, enter `/mcp` and make sure `kotolist` is connected.

**Claude Desktop**

Registering KotoList in Claude Code doesn't make it available in Claude Desktop. Install the KotoList extension instead.

1. Download [the extension file (kotolist.mcpb)](https://github.com/SystemAzmax/KotoList/releases/latest/download/kotolist.mcpb).
2. In Claude Desktop, open "Settings", select "Desktop app", and open the "Extensions" screen.
3. Drag the downloaded file onto that screen.
4. Check the details and select "Install".

- The install screen warns you that the extension gets access to everything on your computer and that Anthropic hasn't verified the developer information. Before you install it, make sure you downloaded the file from the link above.
- All the extension does is start KotoList on this PC and connect to it. It doesn't include the KotoList app, so install KotoList and start it once first.
- The names on the screens may differ depending on the version of Claude Desktop.

**Other apps**

If the app can start an MCP server over standard input and output (stdio), register `kotolist` as the command and `mcp` as the argument. For apps that use a configuration file, select "Copy JSON" under "Settings" > "AI tools" to copy the following. See the app's documentation for where and how to add it.

```json
{
  "mcpServers": {
    "kotolist": {
      "command": "kotolist",
      "args": ["mcp"]
    }
  }
}
```

#### Examples of what to ask

| What you want to do | What to ask |
| --- | --- |
| Check your plans | "Show me My Day in KotoList" |
| Find tasks | "Find tasks that contain 'estimate' in KotoList" |
| Add a task | "Add milk to the Shopping list in KotoList, due tomorrow" |
| Add several tasks | "Find my action items in these meeting notes and add them to the Work list in KotoList" |
| Change a task | "Change the due date of 'Send the estimate' in the Work list to Friday" |
| Add to My Day | "Add 'Send the estimate' in the Work list to My Day" |
| Complete a task | "Complete milk in the Shopping list" |
| Reopen a task | "Reopen the completed task 'Send the estimate'" |

- **It's safest to include the name of the list.** This helps the AI pick the right task when another list has a task with the same name.
- If you ask to add a task without naming a list, it goes into the default list (named "Tasks" at first).
- You can't put tasks directly into the five lists at the top, such as "Important", "Planned" and "Completed". Ask to mark the task as important, set a due date, or complete it instead.
- As when you complete a task in the app, a completed task stays where it is or moves to "Completed" depending on "Completed tasks" in Settings. To move it whatever the setting is, ask "Complete it and move it to Completed".

#### Before you use it

- **Changes made by the AI are saved right away and can't be undone.** The AI may not always do what you expect. When your AI app asks for confirmation before adding or changing something, check the details before you allow it. We recommend not choosing to always allow it. For important data, export a [backup](#backup) first.
- If your tasks or notes contain text from other people, the AI might follow instructions written in that text. Keeping confirmation on helps you notice this.
- The AI can't delete tasks, steps or lists. If you end up with a duplicate task, for example, delete it in KotoList.
- While KotoList is open, changes made by the AI appear right away and are synced. Changes made while KotoList is closed are synced to your other devices the next time you start KotoList.

#### Available tools

Your AI app shows these names.

| Tool | What it does | Add-on |
| --- | --- | --- |
| `list_lists` | Reads your lists | Not needed |
| `list_tasks` | Reads the tasks in a list (including lists such as "My Day") | Not needed |
| `search_tasks` | Searches task titles, notes and steps | Not needed |
| `get_task` | Reads the details of one task | Not needed |
| `create_task` | Adds a task | Needed |
| `update_task` | Changes a task's name, note, due date, reminder, repeat setting, importance or My Day, or moves it to another list | Needed |
| `set_task_completed` | Marks a task as complete or not complete | Needed |
| `add_step` | Adds a step | Needed |
| `update_step` | Renames a step, or marks it as complete or not complete | Needed |
| `create_list` | Creates a list | Needed |
| `rename_list` | Renames a list | Needed |

#### Stop using AI tools

Remove KotoList from your AI app. Your KotoList lists and tasks are kept.

- In Claude Code, run `claude mcp remove --scope user kotolist`.
- In Claude Desktop, open "Settings" > "Desktop app" > "Extensions" and remove KotoList.

### App information

| Item | Description |
| --- | --- |
| About this app | Shows the app version and other information |
| License information | Shows the licenses of the software this app uses |
| User guide | Opens this page (the user guide) in your web browser |
| Release notes | Shows what changed in each version in your web browser |
| More apps | Shows other apps by this app's developer in your web browser |
| Rate this app | Opens the ratings and reviews page in the Microsoft Store |

## 3. Troubleshooting

### Reminder notifications don't appear

- In Windows "Settings" > "System" > "Notifications", make sure notifications and "KotoList" are turned on.
- When "Do not disturb" (focus) is on, notifications don't appear on the screen.
- If your PC was off at the reminder time and was started more than 5 minutes later, the notification isn't shown (this is how Windows works).

### Importing from To Do doesn't work

- If you see "Couldn't connect to To Do", check your internet connection and select "Try again".
- If you see "Couldn't sign in", make sure you're signing in with the Microsoft account you use for To Do (a personal account, or a work or school account).
- Loading takes a while if you have many tasks. To stop, select "Stop". Tasks imported before you stopped are kept.

### Move your data to another PC

Choose "OneDrive" in "Sync to" on both PCs, and your lists and tasks arrive on the new PC (see [Sync with your other devices](#sync-with-your-other-devices)).
If you don't use sync, export your data on the old PC with "Export..." under "Settings" > "Backup", then use "Import..." with that file on the new PC.

### Sync doesn't work

Check the status shown under "Sync" in "Settings".

- If you see "OneDrive wasn't found.", install the OneDrive app for Windows and sign in with your Microsoft account.
- If you see "iCloud Drive wasn't found.", install iCloud for Windows, sign in with the same Apple Account as your iPhone, iPad, or Mac, and turn on iCloud Drive.
- If you see "The KotoList folder isn't in iCloud Drive yet.", first turn on iCloud Drive sync in KotoList on your iPhone, iPad, or Mac. Wait until the folder arrives on your PC, then select "Sync now".
- If changes from another device don't arrive, make sure all your devices use the same "Sync to" option. For OneDrive, also make sure the OneDrive icon on the taskbar shows that it's up to date, OneDrive sync isn't paused, and you're signed in with the same Microsoft account. For iCloud Drive, also make sure you're signed in with the same Apple Account.
- If you see "The sync folder was created by a newer version of KotoList, so it can't be synced.", update KotoList in the Microsoft Store.
- If you see "Files that couldn't be read and were skipped", OneDrive or iCloud Drive may still be delivering the files. Wait a while, then select "Sync now".

### "Data that may have been deleted on another device" appears

This appears on a PC that hasn't synced for a long time (about 90 days). It lists the lists and tasks that may have been deleted on another device in the meantime.

- If you deleted them on another device, select "Delete all".
- If you want to keep them, select "Restore all". They come back on your other devices too.
- If you select "Later", it appears again the next time you select "Sync now".

### After syncing, the same lists appear twice

This happens if you imported from Microsoft To Do on two PCs separately before version 1.1.0. Delete one of each pair of lists.
From version 1.1.0, lists and tasks imported on two PCs are combined into one.

### An AI app can't use KotoList

- **The tools don't appear**: Make sure you closed and reopened the AI app after registering KotoList. In Claude Code, you can reconnect with `/mcp`. Claude Code and Claude Desktop are registered separately, so register KotoList in the one you use. In Claude Desktop, try again in a new chat.
- **`kotolist` can't be found or started**: In Windows "Settings", search for "App execution aliases", open it, and make sure `kotolist.exe` is turned on.
- **The AI asks for access to a folder**: The AI may be trying to read KotoList's data files directly instead of using the tools you registered. Don't allow it, and check the registration. KotoList's tools (such as `list_lists`) work without access to any folder.
- **You see "KotoList's data isn't ready."**: Start KotoList once. You may also see this after an update until you start KotoList.
- **You see "KotoList is making another change."**: Wait a moment, then ask again.
- **The connection drops while you're using it**: This can happen when KotoList is updated. Reconnect in the AI app, or close the AI app and open it again. If Claude Desktop shows that the connection failed or "Server disconnected", also quit it from its icon in the notification area at the right end of the taskbar, then start it again.

### The AI can't add or change tasks

- If you see "This action needs the AI Tools add-on.", buy the add-on under "Settings" > "AI tools". You don't need the add-on just to read.
- If you bought the add-on but it doesn't work, make sure you're signed in to the Microsoft Store app with the Microsoft account you used to buy it. Then open "Settings" again and check the status under "AI tools".
- If you see "Couldn't check whether you have the AI Tools add-on.", check your internet connection, wait a moment, and try again. If you already bought it, selecting "Buy..." won't charge you again.

### The AI changed the wrong list or task

- The previous content can't be restored. Fix it in KotoList or ask the AI to fix it. You can move a task that went into the wrong list to the right one.
- Next time, include the name of the list, as in "milk in the Shopping list".
- Mix-ups are more likely when two or more lists have the same name. Rename them so you can tell them apart.

### KotoList can't be updated

KotoList may not update while an AI app is using it. Quit the AI app, then try the update again in the Microsoft Store.

### I deleted a task or list by mistake

Deleted items can't be restored. If you have a backup file, you can use "Import..." to go back to that point (changes made after the backup are lost).

## 4. Uninstalling

Right-click "KotoList" in the Start menu and select "Uninstall".

- Your KotoList lists, tasks, settings and logs are deleted when you uninstall.
- Backup files you exported with "Export..." stay where you saved them. Delete them if you don't need them.
- If you used sync, the files in the `Apps\KotoList` folder in your OneDrive, or in the "KotoList" folder in your iCloud Drive, are kept too. Delete them if you won't keep syncing on other devices.
- If you used AI tools, KotoList stays registered in your AI apps. Remove it there too (see [Stop using AI tools](#stop-using-ai-tools)).

## Contact

Please report bugs and send requests through [GitHub Issues](https://github.com/SystemAzmax/KotoList/issues).
For privacy, see the [privacy policy](PrivacyPolicy.md#english).
