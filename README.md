# KotoList

English | [日本語](README_ja.md)

KotoList is a simple, lightweight task manager for Windows, made as a new home for your Microsoft To Do tasks. Its Japanese name is ことリスト, which Windows shows when the display language is Japanese.

## Features

- Import your lists and tasks from Microsoft To Do in one go (KotoList only reads your To Do data and never changes it)
- Create lists and tasks, and add steps, notes, due dates, and repeats
- Get reminders as Windows notifications, even when the app is closed
- See your tasks in My Day, Important, Planned, All, and Completed
- Search titles, notes, and steps, and use keyboard shortcuts
- Sync your lists and tasks with your other Windows PCs, iPhone, iPad, and Mac through OneDrive or iCloud Drive (free in the Windows app; iCloud Drive needs version 1.2.0 or later)
- Let AI apps that support MCP, such as Claude, read, add, and change your lists and tasks on your PC (version 1.3.0 or later; reading is free, adding and changing need an add-on sold as a one-time purchase)
- Back up all your data to a JSON file and restore it
- Your data stays on your devices and in your own OneDrive or iCloud Drive, and is never sent to the developer. No account to create, no ads. If you connect an AI app, the content it reads may be sent to its AI service

## Usage

Install KotoList from the Microsoft Store and start "KotoList" from the Start menu.
Type a task in the box and press Enter to add it. Select a task to open its details on the right.

For details on each setting and troubleshooting, see the [User Guide](docs/UserGuide.md). To use KotoList from an AI app, see [AI tools](docs/UserGuide.md#ai-tools).

## Privacy

KotoList does not collect personal information. For details, see the [Privacy Policy](docs/PrivacyPolicy.md#english).

## Contact

Please report bugs and send requests through [GitHub Issues](https://github.com/SystemAzmax/KotoList/issues).

## For Developers

The design document and the build guide are written in Japanese.

- Design document: [docs/KotoList-design.md](docs/KotoList-design.md)
- Build guide: [docs/BuildGuide.md](docs/BuildGuide.md)

### Solution Structure

| Project | Contents |
|---|---|
| `src/KotoList.Core` | Domain models, interfaces, and domain logic (no dependencies) |
| `src/KotoList.Data.Local` | Repositories with EF Core and SQLite |
| `src/KotoList.Import.MsTodo` | Import from Microsoft To Do (Microsoft Graph and MSAL) |
| `src/KotoList.Mcp` | MCP server that lets AI apps read and edit tasks (Windows-independent net10.0) |
| `src/KotoList.Sync` | Sync through a OneDrive or iCloud Drive folder (Windows-independent net10.0; the format is in [docs/sync-format.md](docs/sync-format.md), in Japanese) |
| `src/KotoList.ViewModels` | View models (UI-independent, net10.0) |
| `src/KotoList.WinUI` | Windows UI (WinUI 3, single-project MSIX), Windows-specific services, and DI setup |
| `tests/*` | xUnit v3, Shouldly, and NSubstitute |

Dependencies: `WinUI → ViewModels → Core`, `WinUI → Data.Local / Import.MsTodo / Mcp / Sync → Core`
