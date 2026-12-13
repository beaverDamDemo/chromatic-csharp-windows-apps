# Chromatic Editor

A small WPF plain-text editor for Windows, with tabs and a selection of colorful themes.

## Run

Install the .NET 11 SDK, then run:

```powershell
dotnet run --project .\ChromaticEditor\ChromaticEditor.csproj
```

The editor opens and saves UTF-8 files, preserves a UTF-8 byte-order mark when present, and warns before discarding unsaved changes. Open documents in separate tabs; opening a file that is already open switches to its tab.

Open and Save use the app's themed file browser. Double-click a folder or enter a folder path and choose **Go**; use **Up** to navigate to its parent. You can filter for text files or show all files, and type a file name or full path. Saving without an extension adds `.txt`; replacing an existing file requires confirmation.

Use the tab's **x** button or Ctrl+W to close it. Unsaved changes are confirmed per tab. Closing the window checks each open document.

## Editing

- **Find** opens find and replace. Searches wrap around the document; use **Match case** for case-sensitive searches. **Replace** replaces the selected match, or finds the next match if none is selected.
- **Wrap** toggles word wrap. **Font** selects an installed font and size. The A-/A+ buttons adjust the size, and the status bar shows it as a percentage of the default size. Ctrl+0 resets it.
- Font, size, and wrap settings are saved in `%APPDATA%\ChromaticEditor\editor-settings.json`.
- **Page setup** selects A4, A3, Letter, or Legal paper, orientation, and margins. **Print** opens the Windows printer dialog and prints the active tab using those settings.

## Recovery

While a document has unsaved changes, the app writes a separate recovery draft approximately every two seconds. After an unexpected exit, the app offers drafts one at a time on subsequent launches, with options to restore, discard, or leave them for later. Restored drafts open as unsaved documents; they never overwrite the original automatically. Saving or explicitly discarding a document removes its recovery draft. The last few seconds of edits may be lost in a crash.

Drafts contain plain text in `%APPDATA%\ChromaticEditor\recovery`; protect that folder as you would your documents. Separate running app instances keep their drafts separate.

## Themes

A random theme is selected each time the app opens, different from the last theme used. Choose the palette icon to change the theme without changing your document; hover over it to see the current theme's name. The previous theme name is stored in `%APPDATA%\ChromaticEditor\last-theme.txt` so the next launch can avoid repeating it.

## Shortcuts

Choose **Edit shortcuts JSON** to open `%APPDATA%\ChromaticEditor\keybindings.json`. Save your changes and choose **Reload shortcuts**. Changes are also loaded at startup. Invalid configurations are reported and leave the previous bindings active.

The file is a VS Code-style JSON array. Comments and trailing commas are allowed. User entries extend the defaults; a later entry wins when it uses the same key. Remove a default binding by prefixing its command with `-`:

```jsonc
[
  { "key": "ctrl+s", "command": "-workbench.action.files.save" },
  { "key": "ctrl+alt+s", "command": "workbench.action.files.save" }
]
```

Supported commands and defaults:

| Command | Default |
| --- | --- |
| `workbench.action.files.newUntitledFile` | Ctrl+N |
| `workbench.action.files.openFile` | Ctrl+O |
| `workbench.action.files.save` | Ctrl+S |
| `workbench.action.files.saveAs` | Ctrl+Shift+S |
| `workbench.action.files.close` | Ctrl+W |
| `workbench.action.files.print` | Ctrl+P |
| `workbench.action.files.pageSetup` | Ctrl+Shift+P |
| `actions.find` | Ctrl+F |
| `editor.action.startFindReplaceAction` | Ctrl+H |
| `editor.action.toggleWordWrap` | Alt+Z |
| `workbench.action.zoomIn` | Ctrl+plus or Ctrl+numpad plus |
| `workbench.action.zoomOut` | Ctrl+minus or Ctrl+numpad minus |
| `workbench.action.zoomReset` | Ctrl+0 |

This is a subset of VS Code's format: single key combinations with `ctrl`, `shift`, `alt`, or `win` modifiers are supported. Chords, `when` conditions, command arguments, and other VS Code commands are not supported. Standard text-editing shortcuts such as copy and paste are provided by WPF and are not configurable here. Windows may reserve some combinations.

To run the shortcut, theme, search, and recovery checks:

```powershell
dotnet run --project .\ChromaticEditor.Tests\ChromaticEditor.Tests.csproj
```

## Installing and updates

Download `ChromaticEditor-editor-Setup.exe` or `ChromaticTables-tables-Setup.exe` from the [latest release](https://github.com/beaverDamDemo/chromatic-csharp-windows-apps/releases/latest) and run it. No administrator rights are needed; each app installs into `%LOCALAPPDATA%`.

Installed apps check GitHub Releases at startup. A newer version is downloaded in the background and the status bar shows **Update x.y.z ready**; it installs when you close the app, so open work is never interrupted. Copies started with `dotnet run` or from Visual Studio don't check for updates.

### Publishing a release

Update checks use [Velopack](https://velopack.io). To publish a new version of both apps, push a version tag:

```powershell
git tag v1.0.1
git push origin v1.0.1
```

The **Release** GitHub Actions workflow runs the checks, builds both apps, and publishes the GitHub release `v1.0.1` containing the installers and update packages. Versions must increase: installed apps only update to a higher version.

To build the installers locally without publishing (requires `dotnet tool install -g vpk`):

```powershell
.\scripts\release.ps1 -Version 1.0.1
```
