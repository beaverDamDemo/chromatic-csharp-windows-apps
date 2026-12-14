# ChromaticTables

WPF table viewer for CSV, `.xlsx` and `.ods` files. See the [root README](../README.md) for setup and releases.

## Run and test

```powershell
dotnet run --project .\ChromaticTables\ChromaticTables.csproj [path\to\file.csv]
dotnet run --project .\ChromaticTables.Tests\ChromaticTables.Tests.csproj
```

## Notes for development

- Files are read with ExcelDataReader (`.xlsx`) and Reglet.Ods (`.ods`) in `WorkbookLoader.cs`. The source file is never modified; edits are saved as a new CSV.
- Load limits: 50,000 rows and 512 columns per sheet, 2,000,000 cells per file. Larger files show an error instead of being truncated.
- Filters (`TableFilter.cs`) all apply together. Number comparisons skip cells that aren't numbers; with "any column", negated conditions (does not contain, not equal, is empty) mean no cell matches.
- Deleting rows and editing cells only change the in-memory copy; "Save sheet copy" writes it to a new CSV and "Save as Excel" writes all sheets to a new `.xlsx` (`XlsxExport.cs`).
- Undo/redo (`TableHistory.cs`) records grid edits through `DataTable` events; paste, fill down, replace, inserts and deletes go through the history so each is one undo step.
- "Open with" is registered per user in `HKCU\Software\Classes` (`Shared/FileAssociations.cs`) on install, update and each start of an installed copy, and removed on uninstall.
- Themes come from `ChromaticEditor/Themes.cs`, which is linked into this project.
- User data lives in `%APPDATA%\ChromaticTables\`: `theme.txt` and per-file view settings (hidden columns, sort, filters) in `views\`.
