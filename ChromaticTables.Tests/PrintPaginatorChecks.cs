using System.Data;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Xps.Packaging;
using ChromaticTables;

internal static class PrintPaginatorChecks
{
    public static void Run(string directory)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var table = new DataTable();
                table.Columns.Add("A", typeof(string));
                table.Rows.Add(new string('x', 4000));
                table.Rows.Add("last");
                var rows = table.DefaultView.Cast<DataRowView>().ToArray();
                var paginator = new TablePrintPaginator(rows, ["A"], ["A"], [100], new Size(200, 200), 20);
                if (paginator.GetPage(0) == DocumentPage.Missing)
                    throw new Exception("The first print-preview page is missing.");
                paginator.ComputePageCount();
                if (paginator.PageCount < 2 || paginator.GetPage(paginator.PageCount - 1) == DocumentPage.Missing ||
                    paginator.GetPage(paginator.PageCount) != DocumentPage.Missing)
                    throw new Exception($"Print pagination did not split long rows across pages (count: {paginator.PageCount}).");
                string path = Path.Combine(directory, "preview-test.xps");
                try
                {
                    using (var document = new XpsDocument(path, FileAccess.ReadWrite))
                        XpsDocument.CreateXpsDocumentWriter(document).Write(paginator);
                    using (var document = new XpsDocument(path, FileAccess.Read))
                    {
                        FixedDocumentSequence sequence = document.GetFixedDocumentSequence();
                        int pages = sequence.References[0].GetDocument(false).Pages.Count;
                        if (pages != paginator.PageCount)
                            throw new Exception("Printed XPS page count differs from the preview.");
                    }
                }
                finally
                {
                    if (File.Exists(path)) File.Delete(path);
                }
                var pagedContent = new TablePrintPaginator(rows, ["A"], ["A"], [100], new Size(200, 200), 20);
                var layout = new PrintLayoutPaginator(pagedContent, new Size(200, 200), 20,
                    "Heading", "Page {page}", false);
                layout.ComputePageCount();
                var range = new PageRangePaginator(layout, 2, 2);
                if (range.PageCount != 1 || range.GetPage(0) == DocumentPage.Missing ||
                    range.GetPage(1) != DocumentPage.Missing)
                    throw new Exception("The requested page range was not selected.");
                var fitContent = new TablePrintPaginator(rows, ["A"], ["A"], [100], new Size(200, 200), 20);
                var fit = new PrintLayoutPaginator(fitContent, new Size(200, 200), 20,
                    "Heading", "Page {page}", true);
                fit.ComputePageCount();
                if (fit.PageCount != 1 || fit.GetPage(0) == DocumentPage.Missing)
                    throw new Exception("Fit-to-one-page did not fit the complete table.");
                VerifyOutput(path, fit, "last", "Page 1");
                VerifyOutput(path, range, expectedFooter: "Page 2");
                EditingWorkflowChecks.Run(directory);
                FilterAndDeleteChecks.Run(directory);
                EditToolsChecks.Run(directory);
                ThemeChecks.Run(directory);
                FileAndColumnChecks.Run(directory);

                var viewerTable = new DataTable();
                viewerTable.Columns.Add("A", typeof(string));
                viewerTable.Columns.Add("B", typeof(string));
                viewerTable.Columns.Add("C", typeof(string));
                viewerTable.Columns.Add("D", typeof(string));
                viewerTable.Rows.Add("Name", "Team", "Amount", "City");
                viewerTable.Rows.Add("Alice", "Design", "120", "Paris");
                viewerTable.Rows.Add("Bob", "Support", "75", "Oslo");
                var window = new MainWindow(Path.Combine(directory, "layout-views"));
                var sheets = (ComboBox)window.FindName("SheetChoice");
                sheets.ItemsSource = new[] { new SheetData("Sheet", viewerTable) };
                sheets.DisplayMemberPath = nameof(SheetData.Name);
                sheets.SelectedIndex = 0;
                var grid = (DataGrid)window.FindName("TableGrid");
                if (grid.Items.Count != 3) throw new Exception("Loaded table does not show all rows.");
                var header = (CheckBox)window.FindName("HeaderCheck");
                header.IsChecked = true;
                header.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (grid.Items.Count != 2 || !grid.Columns[0].Header.ToString()!.Contains("Name"))
                    throw new Exception("Header selection did not update the grid.");
                var filter = (TextBox)window.FindName("FilterText");
                filter.Text = "ali";
                ((Button)window.FindName("FilterButton")).RaiseEvent(
                    new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (grid.Items.Count != 1 || ((DataRowView)grid.Items[0])["A"].ToString() != "Alice")
                    throw new Exception("The filter controls did not update the grid.");
                var freeze = (CheckBox)window.FindName("FreezeCheck");
                freeze.IsChecked = true;
                freeze.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (grid.FrozenColumnCount != 1) throw new Exception("The first column was not frozen.");
                grid.Columns[0].SortDirection = ListSortDirection.Ascending;
                grid.Columns[0].Header = "A: Name ↑1";
                var selectedCell = new DataGridCellInfo(grid.Items[0], grid.Columns[1]);
                grid.SelectedCells.Add(selectedCell);
                grid.CurrentCell = selectedCell;
                new WindowInteropHelper(window).EnsureHandle();
                table.Rows[0]["A"] = new string('x', 20000);
                var preview = new PrintPreviewWindow(window, rows, ["A"], ["A"], [100], "Test");
                preview.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var image = (System.Windows.Shapes.Rectangle)preview.FindName("PageImage");
                if (image.Fill is null) throw new Exception("Print preview did not render a page.");
                var next = (Button)preview.FindName("NextButton");
                if (!next.IsEnabled) throw new Exception("Print preview did not enable next page.");
                next.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (!((TextBlock)preview.FindName("PageLabel")).Text.StartsWith("Page 2", StringComparison.Ordinal))
                    throw new Exception("Print preview did not advance to the next page.");
                LayoutChecks.Run(window, preview);
                preview.Close();
                window.Close();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Exception("Print paginator check failed.", failure);
    }

    private static void VerifyOutput(string path, DocumentPaginator paginator, string? expectedBody = null,
        string expectedFooter = "Page ")
    {
        try
        {
            using (var document = new XpsDocument(path, FileAccess.ReadWrite))
                XpsDocument.CreateXpsDocumentWriter(document).Write(paginator);
            using (var document = new XpsDocument(path, FileAccess.Read))
            {
                FixedDocumentSequence sequence = document.GetFixedDocumentSequence();
                if (sequence.References[0].GetDocument(false).Pages.Count != 1)
                    throw new Exception("The printed layout did not produce the expected page count.");
            }
            using var archive = ZipFile.OpenRead(path);
            var pages = archive.Entries.Where(entry => entry.FullName.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase));
            string content = string.Join("", pages.Select(entry =>
            {
                using var reader = new StreamReader(entry.Open());
                return reader.ReadToEnd();
            }));
            if (!content.Contains("Heading", StringComparison.Ordinal) ||
                !content.Contains(expectedFooter, StringComparison.Ordinal))
                throw new Exception("The printed page did not include its header and footer.");
            if (expectedBody is not null && !content.Contains(expectedBody, StringComparison.Ordinal))
                throw new Exception("The fitted printout omitted table rows.");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
