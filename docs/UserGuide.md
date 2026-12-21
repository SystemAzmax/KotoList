# KotoList User Guide

English | [日本語](UserGuide_ja.md)

KotoList is a simple, lightweight task manager. Keep your to-dos in lists, and use due dates and reminders so nothing slips through.
You can bring over all your lists and tasks from Microsoft To Do at once.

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
| Move to another list | Drag a task onto a list on the left, or right-click the task and choose a list under "Move to list". The task goes to the top of that list |
| Open the details | Select a task to open its details on the right. Select "Close" to close them |
| Search | Type in "Search" at the top and press Enter to search task titles, notes and steps. Clear the search box to return to the list |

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
| Import from Microsoft To Do | Imports your lists and tasks from To Do (see [Import from Microsoft To Do](#import-from-microsoft-to-do)) |
| Backup | Exports all your lists and tasks to a file, or restores them from an exported file (see [Backup](#backup)) |
| Privacy policy | Opens the privacy policy in your web browser |

### Backup

Export all your lists and tasks to a JSON file so you can restore them on another PC or after reinstalling the app.

- Select "Export..." and choose where to save the file. Completed tasks are included.
- Select "Import..." and choose an exported file. **All** your current lists and tasks are replaced with the file's content (they aren't merged). This can't be undone, so export your current data first if you need it.

### App info

| Item | Description |
| --- | --- |
| About this app | Shows the app version and other information |
| License information | Shows the licenses of the software this app uses |
| User guide | Opens this page (the user guide) in your web browser |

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

On the old PC, export your data with "Export..." under "Settings" > "Backup", then use "Import..." with that file on the new PC.
KotoList stores your data only on your PC, so it isn't synced between PCs automatically.

### I deleted a task or list by mistake

Deleted items can't be restored. If you have a backup file, you can use "Import..." to go back to that point (changes made after the backup are lost).

## 4. Uninstalling

Right-click "KotoList" in the Start menu and select "Uninstall".

- Your KotoList lists, tasks, settings and logs are deleted when you uninstall.
- Backup files you exported with "Export..." stay where you saved them. Delete them if you don't need them.

## Contact

Please report bugs and send requests through [GitHub Issues](https://github.com/SystemAzmax/KotoList/issues).
For privacy, see the [privacy policy](PrivacyPolicy.md#english).
