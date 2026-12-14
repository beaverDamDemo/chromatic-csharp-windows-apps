# Chromatic apps

Two WPF apps for Windows: **ChromaticEditor** (text editor) and **ChromaticTables** (table viewer).

## Download

| App | Program Files (all users, needs admin) | Just for me (no admin) |
| --- | --- | --- |
| Chromatic Editor | [ChromaticEditor-editor.msi](https://github.com/beaverDamDemo/chromatic-csharp-windows-apps/releases/latest/download/ChromaticEditor-editor.msi) | [ChromaticEditor-editor-Setup.exe](https://github.com/beaverDamDemo/chromatic-csharp-windows-apps/releases/latest/download/ChromaticEditor-editor-Setup.exe) |
| Chromatic Tables | [ChromaticTables-tables.msi](https://github.com/beaverDamDemo/chromatic-csharp-windows-apps/releases/latest/download/ChromaticTables-tables.msi) | [ChromaticTables-tables-Setup.exe](https://github.com/beaverDamDemo/chromatic-csharp-windows-apps/releases/latest/download/ChromaticTables-tables-Setup.exe) |

The `.msi` installs into `C:\Program Files`; the `Setup.exe` installs into your user profile (`%LocalAppData%`). Windows may warn that the app is unrecognized because it is not code-signed: choose **More info → Run anyway**. The apps update themselves. Older versions are on the [Releases page](https://github.com/beaverDamDemo/chromatic-csharp-windows-apps/releases).

Chromatic Tables adds itself to right-click → **Open with** for `.csv`, `.xlsx` and `.ods` files. It does not change your default app; to make it the default, use **Open with → Choose another app → Always**.

## Development

Requirements:

- Windows
- [.NET 11 SDK](https://dotnet.microsoft.com/download)

### Run

```powershell
dotnet run --project .\ChromaticEditor\ChromaticEditor.csproj
dotnet run --project .\ChromaticTables\ChromaticTables.csproj
```

### Test

```powershell
dotnet run --project .\ChromaticEditor.Tests\ChromaticEditor.Tests.csproj
dotnet run --project .\ChromaticTables.Tests\ChromaticTables.Tests.csproj
```

### Project layout

| Folder | Contents |
| --- | --- |
| `ChromaticEditor/`, `ChromaticTables/` | The apps |
| `*.Tests/` | Console-app checks for each app |
| `Shared/` | Code linked into both apps (auto-updater) |
| `scripts/release.ps1` | Builds installers with [Velopack](https://velopack.io) |
| `.github/workflows/release.yml` | Publishes a GitHub release when a version tag is pushed |

### Release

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
