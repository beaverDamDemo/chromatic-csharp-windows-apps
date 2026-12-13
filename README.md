# Chromatic apps

Two WPF apps for Windows: **ChromaticEditor** (text editor) and **ChromaticTables** (table viewer).

## Requirements

- Windows
- [.NET 11 SDK](https://dotnet.microsoft.com/download)

## Run

```powershell
dotnet run --project .\ChromaticEditor\ChromaticEditor.csproj
dotnet run --project .\ChromaticTables\ChromaticTables.csproj
```

## Test

```powershell
dotnet run --project .\ChromaticEditor.Tests\ChromaticEditor.Tests.csproj
dotnet run --project .\ChromaticTables.Tests\ChromaticTables.Tests.csproj
```

## Project layout

| Folder | Contents |
| --- | --- |
| `ChromaticEditor/`, `ChromaticTables/` | The apps |
| `*.Tests/` | Console-app checks for each app |
| `Shared/` | Code linked into both apps (auto-updater) |
| `scripts/release.ps1` | Builds installers with [Velopack](https://velopack.io) |
| `.github/workflows/release.yml` | Publishes a GitHub release when a version tag is pushed |

## Release

Push a version tag higher than the last one:

```powershell
git tag v1.0.1
git push origin v1.0.1
```

GitHub Actions runs the tests, builds both apps, and publishes the release. Installed apps download it in the background and install it when closed. Copies started with `dotnet run` don't update.

To build installers locally without publishing (needs `dotnet tool install -g vpk`):

```powershell
.\scripts\release.ps1 -Version 1.0.1 -OutputDir C:\temp\releases
```
