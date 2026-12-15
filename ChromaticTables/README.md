# ChromaticTables

WPF table viewer for CSV, `.xlsx` and `.ods` files. See the [root README](../README.md) for setup and releases.

## Run and test

```powershell
dotnet run --project .\ChromaticTables\ChromaticTables.csproj [path\to\file.csv]
dotnet run --project .\ChromaticTables.Tests\ChromaticTables.Tests.csproj
```

## Notes for development

- Files are read with ExcelDataReader (`.xlsx`) and Reglet.Ods (`.ods`) in `WorkbookLoader.cs`. Edits stay in memory until saved; the opened file is only replaced if the user picks it in Save as and confirms.
- Load limits: 50,000 rows and 512 columns per sheet, 2,000,000 cells per file. Larger files show an error instead of being truncated.
- Filters (`TableFilter.cs`) all apply together. Number comparisons skip cells that aren't numbers; with "any column", negated conditions (does not contain, not equal, is empty) mean no cell matches.
- Saving (`MainWindow.Saving.cs`): Save as (Ctrl+Shift+S) writes all sheets as `.xlsx` or `.ods` (`WorkbookExport.cs`, values only) or the current sheet as CSV; Ctrl+S then saves to that file again. Replacing a file is confirmed, with an extra warning when it is the opened spreadsheet, since its formulas and formatting are not kept. Closing or opening another file with unsaved edits offers Save / Don't save / Cancel.
- Whole columns are selected with Ctrl+click / Shift+click on headers or Ctrl+Space (`MainWindow.Columns.cs`); they are highlighted through column styles rather than by selecting every cell. Delete removes them as one undo step.
- Undo/redo (`TableHistory.cs`) records grid edits through `DataTable` events; paste, fill down, replace, inserts and row and column deletes go through the history so each is one undo step.
- After install and update the app refreshes the Windows icon cache (`Shared/ShellIcons.cs`), because the exe path doesn't change between versions and Windows would keep showing an old icon.
- "Open with" is registered per user in `HKCU\Software\Classes` (`Shared/FileAssociations.cs`) on install, update and each start of an installed copy, and removed on uninstall.
- Themes come from `ChromaticEditor/Themes.cs`, which is linked into this project.
- User data lives in `%APPDATA%\ChromaticTables\`: `theme.txt` and per-file view settings (hidden columns, sort, filters) in `views\`.
