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
- Saving (`MainWindow.Saving.cs`): Save as (Ctrl+Shift+S) writes all sheets as `.xlsx` or `.ods` (`WorkbookExport.cs`) or the current sheet as CSV; Ctrl+S then saves to that file again. Replacing a file is confirmed. Closing, opening another file or starting a new one (Ctrl+N) with unsaved edits offers Save / Don't save / Cancel.
- Keeping formatting: the loader keeps an opened `.xlsx`/`.ods` in memory and records each row's and column's place in the file and each cell's original text (`SourceInfo.cs`, `SourcePositions`, carried through undo by `TableHistory`). A save re-reads that original with Reglet and copies styles, widths, heights, merges, images and page setup to where the cells are now; unchanged cells keep formulas unless rows or columns of the sheet moved, then their values are saved. Anything that fails there falls back to a values-only save with a message.
- CSV files are saved back with the separator, encoding and line breaks they were read with (`CsvFormat`, detected in `WorkbookLoader.DetectCsvFormat`, which also tells ExcelDataReader what to use). New CSV files use UTF-8 with BOM and the language's list separator.
- Whole columns are selected by clicking a header, dragging across headers, Ctrl+click / Shift+click, or Ctrl+Space; dragging an already selected header moves the column, and the header's ⇅ button or right-click menu sorts (`MainWindow.Columns.cs`); they are highlighted through column styles rather than by selecting every cell. Delete removes them as one undo step, Ctrl+C copies them, and columns can be inserted left or right of another.
- Recovery (`MainWindow.Recovery.cs`, using `ChromaticEditor/RecoveryStore.cs`): while there are unsaved edits, all sheets are written to `recovery\` every 5 seconds; the next start offers drafts no other window holds a lock on.
- Recent files (`MainWindow.Recent.cs`, using `ChromaticEditor/RecentFiles.cs`) are under the arrow next to Open; files can also be dropped on the window.
- Undo/redo (`TableHistory.cs`) records grid edits through `DataTable` events; paste, fill down, replace, inserts and row and column deletes go through the history so each is one undo step.
- After install and update the app refreshes the Windows icon cache (`Shared/ShellIcons.cs`), because the exe path doesn't change between versions and Windows would keep showing an old icon.
- "Open with" is registered per user in `HKCU\Software\Classes` (`Shared/FileAssociations.cs`) on install, update and each start of an installed copy, and removed on uninstall.
- Themes come from `ChromaticEditor/Themes.cs`, which is linked into this project.
- User data lives in `%APPDATA%\ChromaticTables\`: `theme.txt`, `recent.json`, recovery drafts in `recovery\` and per-file view settings (hidden columns, sort, filters) in `views\`.
