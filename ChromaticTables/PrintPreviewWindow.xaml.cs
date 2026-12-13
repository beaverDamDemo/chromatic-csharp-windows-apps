using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Printing;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ChromaticTables;

public partial class PrintPreviewWindow : Window
{
    private readonly IReadOnlyList<DataRowView> rows;
    private readonly string[] columns;
    private readonly string[] headers;
    private readonly double[] widths;
    private readonly string jobName;
    private PrintLayoutPaginator? paginator;
    private int pageIndex;
    private double margin;

    internal PrintPreviewWindow(Window owner, IReadOnlyList<DataRowView> rows, string[] columns,
        string[] headers, double[] widths, string jobName)
    {
        InitializeComponent();
        MainWindow.ApplyDialogTheme(owner, this);
        this.rows = rows;
        this.columns = columns;
        this.headers = headers;
        this.widths = widths;
        this.jobName = jobName;
        MarginBox.Text = 0.5.ToString(CultureInfo.CurrentCulture);
        Loaded += (_, _) => UpdatePreview();
    }

    private (double Width, double Height) PaperInches =>
        ((ComboBoxItem)PaperChoice.SelectedItem).Content.ToString() switch
        {
            "Letter" => (8.5, 11),
            "Legal" => (8.5, 14),
            "A3" => (297.0 / 25.4, 420.0 / 25.4),
            _ => (210.0 / 25.4, 297.0 / 25.4)
        };

    private void UpdatePreview()
    {
        if (!double.TryParse(MarginBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double inches) ||
            !double.IsFinite(inches) || inches < 0 || inches > 5)
        {
            new ErrorDialog(this, "Enter a margin between 0 and 5 inches.").ShowDialog();
            return;
        }
        var (width, height) = PaperInches;
        if (LandscapeChoice.IsChecked == true) (width, height) = (height, width);
        var size = new Size(width * 96, height * 96);
        double newMargin = inches * 96;
        if (size.Width - 2 * newMargin < 36 || size.Height - 2 * newMargin < 80)
        {
            new ErrorDialog(this, "The margin is too large for this paper size.").ShowDialog();
            return;
        }
        PrintLayoutPaginator updated;
        try
        {
            var table = new TablePrintPaginator(rows, columns, headers, widths, size, newMargin);
            updated = new PrintLayoutPaginator(table, size, newMargin,
                HeaderText.Text, FooterText.Text, FitOnePage.IsChecked == true);
        }
        catch (ArgumentException ex)
        {
            new ErrorDialog(this, ex.Message).ShowDialog();
            return;
        }
        margin = newMargin;
        paginator = updated;
        pageIndex = 0;
        ShowPage();
    }

    private void ShowPage()
    {
        if (paginator is null) return;
        DocumentPage page = paginator.GetPage(pageIndex);
        if (page == DocumentPage.Missing) return;
        PageImage.Width = paginator.PageSize.Width;
        PageImage.Height = paginator.PageSize.Height;
        PageImage.Fill = new VisualBrush(page.Visual);
        PreviousButton.IsEnabled = pageIndex > 0;
        NextButton.IsEnabled = !paginator.IsPageCountValid || pageIndex + 1 < paginator.PageCount;
        PageLabel.Text = paginator.IsPageCountValid
            ? $"Page {pageIndex + 1} of {paginator.PageCount}"
            : $"Page {pageIndex + 1}";
    }

    private void Update_Click(object sender, RoutedEventArgs e) => UpdatePreview();

    private void Previous_Click(object sender, RoutedEventArgs e)
    {
        if (pageIndex == 0) return;
        pageIndex--;
        ShowPage();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (paginator is null || paginator.GetPage(pageIndex + 1) == DocumentPage.Missing) return;
        pageIndex++;
        ShowPage();
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        // Rebuild so pending setup edits cannot be silently ignored.
        PrintLayoutPaginator? previous = paginator;
        UpdatePreview();
        if (paginator is null || ReferenceEquals(paginator, previous)) return;
        try
        {
            paginator.ComputePageCount();
            DocumentPaginator toPrint = paginator;
            if (PageFrom.Text.Length > 0 || PageTo.Text.Length > 0)
            {
                if (!int.TryParse(PageFrom.Text, out int from) || !int.TryParse(PageTo.Text, out int to) ||
                    from < 1 || to < from || to > paginator.PageCount)
                {
                    new ErrorDialog(this, $"Enter a page range from 1 to {paginator.PageCount}, or leave both fields blank.").ShowDialog();
                    return;
                }
                toPrint = new PageRangePaginator(paginator, from, to);
            }
            var (width, height) = PaperInches;
            PageOrientation requestedOrientation = LandscapeChoice.IsChecked == true
                ? PageOrientation.Landscape : PageOrientation.Portrait;
            var ticket = new PrintTicket
            {
                PageMediaSize = new PageMediaSize(width * 96, height * 96),
                PageOrientation = requestedOrientation
            };
            var dialog = new PrintDialog { PrintTicket = ticket };
            if (dialog.ShowDialog() != true) return;
            if (dialog.PrintQueue is not PrintQueue queue)
            {
                new ErrorDialog(this, "No printer was selected.").ShowDialog();
                return;
            }
            PrintTicket selected = dialog.PrintTicket;
            if (selected.PageMediaSize?.Width is double selectedWidth &&
                selected.PageMediaSize.Height is double selectedHeight &&
                (Math.Abs(selectedWidth - width * 96) > 2 || Math.Abs(selectedHeight - height * 96) > 2))
            {
                new ErrorDialog(this, "The printer changed the paper size. Choose matching settings in the preview and try again.").ShowDialog();
                return;
            }
            if (selected.PageOrientation is PageOrientation orientation && orientation != requestedOrientation)
            {
                new ErrorDialog(this, "The printer changed the orientation. Choose matching settings in the preview and try again.").ShowDialog();
                return;
            }
            PrintCapabilities capabilities = queue.GetPrintCapabilities(selected);
            if (capabilities.OrientedPageMediaWidth is double actualWidth &&
                capabilities.OrientedPageMediaHeight is double actualHeight &&
                (Math.Abs(actualWidth - paginator.PageSize.Width) > 2 ||
                 Math.Abs(actualHeight - paginator.PageSize.Height) > 2))
            {
                new ErrorDialog(this, "The printer cannot use the preview's paper size and orientation. Choose supported settings and try again.").ShowDialog();
                return;
            }
            PageImageableArea? area = capabilities.PageImageableArea;
            if (area is not null &&
                (margin < area.OriginWidth || margin < area.OriginHeight ||
                 paginator.PageSize.Width - margin > area.OriginWidth + area.ExtentWidth ||
                 paginator.PageSize.Height - margin > area.OriginHeight + area.ExtentHeight))
            {
                new ErrorDialog(this, "The margins are outside the printer's printable area. Increase the margin and update the preview.").ShowDialog();
                return;
            }
            dialog.PrintDocument(toPrint, jobName);
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException or
                                  ArgumentException or Win32Exception or IOException or
                                  UnauthorizedAccessException or SecurityException)
        {
            new ErrorDialog(this, $"Could not print the table:\n{ex.Message}").ShowDialog();
        }
    }
}
