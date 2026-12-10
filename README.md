# ことリスト（KotoList）

Microsoft To Do からの移行先になる、シンプルで軽いタスク管理アプリ（Windows / Microsoft Store）。

- 設計書: [docs/KotoList-design.md](docs/KotoList-design.md)
- ビルド手順: [docs/BuildGuide.md](docs/BuildGuide.md)

## ソリューション構成

| プロジェクト | 内容 |
|---|---|
| `src/KotoList.Core` | ドメインモデル、インターフェース、ドメインロジック（依存なし） |
| `src/KotoList.Data.Local` | EF Core + SQLite によるリポジトリの実装 |
| `src/KotoList.Import.MsTodo` | Microsoft To Do からの取り込み（Microsoft Graph + MSAL） |
| `src/KotoList.ViewModels` | ViewModel（UI 非依存、net10.0） |
| `src/KotoList.WinUI` | Windows 版の UI（WinUI 3、単一プロジェクト MSIX）、Windows 固有のサービス、DI の構成 |
| `tests/*` | xUnit v3 + Shouldly + NSubstitute |

依存の向き: `WinUI → ViewModels → Core`、`WinUI → Data.Local / Import.MsTodo → Core`
