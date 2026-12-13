# Chromatic Tables

A Windows table viewer and basic editor. It opens CSV, Excel `.xlsx`, and LibreOffice Calc `.ods` files without requiring Office or LibreOffice.

Run from the workspace:

```powershell
dotnet run --project .\ChromaticTables\ChromaticTables.csproj
```

Choose the **Open file** folder icon (or press Ctrl+O) to use the Windows file picker, then choose a sheet from the dropdown. Hover over toolbar icons for their names and actions. Column letters and original row numbers identify the cells. CSV delimiters and encoding are detected automatically. The application does not modify the source file.

Use the palette button in the **Theme** group to cycle through 20 Chromatic color themes. The selected theme is remembered in `%APPDATA%\ChromaticTables\theme.txt` and also applies to the print preview.

## Working with a table

- Use **Columns** to choose which columns are visible. Drag a column heading's edge to resize it. **Freeze first column** keeps the first visible column in place while scrolling horizontally; headings stay visible when scrolling vertically.
- The first row is data by default. Check **First row is header** to show it in the column headings and exclude it from the data rows, filtering and sorting.
- Enter text under **Find / filter**, choose a column or **All columns**, and select **Apply** (or press Enter). The filter matches text without case sensitivity. The active filter appears as a label; use its **×** button to show all rows again.
- Click a column heading to sort it; each new sort becomes the primary key, with earlier sorts breaking ties. Click a heading again to reverse its direction, and **Clear sort** resets the order. Numeric and date-like columns sort by displayed value; other columns sort alphabetically.
- Select cells and press Ctrl+C or choose **Copy** to copy them. Use Shift or Ctrl while selecting to extend the selection.
- Double-click a cell or select it and start typing to edit its displayed value. Choose **Save copy** to write the entire current sheet, including hidden columns and filtered-out rows, to a new UTF-8 CSV in original row order. Choose a new name: this action will not overwrite any existing file, including the original. For XLSX and ODS, the CSV contains displayed values from the selected sheet only—not formulas, formatting, other sheets, or spreadsheet features. Save each changed sheet separately. The app warns before discarding unsaved edits when opening another file or closing.
- **Export** saves the visible columns and currently filtered, sorted rows to a separate UTF-8 CSV file. If the first row is a header, it is included. Spreadsheet applications may interpret values beginning with `=`, `+`, `-`, or `@` as formulas.

Filters, header selection, column visibility and widths, frozen-column choice, and sorting are remembered separately for each file and sheet in `%APPDATA%\ChromaticTables\views`. Filter text is stored in those files as plain text. View settings are saved when opening another file or closing the app.

## Printing

**Preview** in the Print group displays the current visible columns and filtered, sorted rows, with column headings repeated on each page. Choose A4, A3, Letter or Legal, portrait or landscape, and a margin in inches; select **Update preview** to apply changes. Column widths fit the page width by default; **Fit entire table on one page** scales the table vertically as well, which may make large tables difficult to read. Hide columns or use larger paper if columns are too narrow. Add optional header and footer text; `{page}` inserts the page number. Use **Previous** and **Next** to inspect pages. Enter a first and last page to print a range, or leave both blank for all pages, then choose **Print**. The preview checks the printer's available paper and printable area before printing.

You can also pass a file path when launching the executable, or drag a supported file onto it.

This viewer displays cell values rather than recreating the spreadsheet's layout, charts, images, or merged cells. Number formatting is best effort. Formulas use the values last saved by the spreadsheet application; formulas without a cached value may appear blank or as "(not calculated)".

To keep memory use bounded, a sheet can have up to 50,000 rows and 512 columns, with at most 2,000,000 displayed cells across the file. Larger files show an error instead of being silently truncated.

Run the format checks:

```powershell
dotnet run --project .\ChromaticTables.Tests\ChromaticTables.Tests.csproj
```
