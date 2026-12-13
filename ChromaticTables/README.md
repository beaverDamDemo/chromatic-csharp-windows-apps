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
- Themes come from `ChromaticEditor/Themes.cs`, which is linked into this project.
- User data lives in `%APPDATA%\ChromaticTables\`: `theme.txt` and per-file view settings in `views\`.
