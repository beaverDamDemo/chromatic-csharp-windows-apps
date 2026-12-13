using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ChromaticTables;

internal sealed class TablePrintPaginator : DocumentPaginator, IDocumentPaginatorSource
{
    private readonly IReadOnlyList<DataRowView> rows;
    private readonly string[] columns;
    private readonly string[] headers;
    private readonly double[] widths;
    private readonly double margin;
    private readonly double headerHeight;
    private readonly List<(int Row, double Offset)> starts = [(0, 0)];
    private bool complete;
    private const double CellPadding = 4;
    private const double FontSize = 11;

    public TablePrintPaginator(IReadOnlyList<DataRowView> rows, string[] columns, string[] headers,
        double[] columnWidths, Size pageSize, double margin)
    {
        this.rows = rows;
        this.columns = columns;
        this.headers = headers;
        this.margin = margin;
        PageSize = pageSize;
        double availableWidth = pageSize.Width - 2 * margin;
        double totalWidth = columnWidths.Sum();
        widths = columnWidths.Select(width => availableWidth * width / totalWidth).ToArray();
        if (widths.Any(width => width < 2 * CellPadding + 1))
            throw new ArgumentException("Columns are too narrow to print. Hide some columns, use landscape paper, or reduce the margin.");
        headerHeight = Math.Max(32, headers.Select((header, i) =>
            Format(header, widths[i]).Height + 2 * CellPadding).Max());
        if (headerHeight + 24 > pageSize.Height - 2 * margin)
            throw new ArgumentException("Column headings are too tall to fit on a page. Hide columns or use larger paper.");
    }

    public override bool IsPageCountValid => complete;
    public override int PageCount => complete ? starts.Count : 0;
    public override Size PageSize { get; set; }
    public override IDocumentPaginatorSource Source => this;
    DocumentPaginator IDocumentPaginatorSource.DocumentPaginator => this;
    public double MinimumPageHeight => headerHeight + 24 + 2 * margin;

    public override DocumentPage GetPage(int pageNumber)
    {
        if (pageNumber < 0) throw new ArgumentOutOfRangeException(nameof(pageNumber));
        while (starts.Count <= pageNumber && !complete)
            RenderPage(starts.Count - 1, false);
        if (pageNumber >= starts.Count) return DocumentPage.Missing;
        return RenderPage(pageNumber, true);
    }

    public override void ComputePageCount()
    {
        while (!complete) RenderPage(starts.Count - 1, false);
    }

    public double MeasureContentHeight()
    {
        double height = headerHeight;
        foreach (DataRowView row in rows)
            height += RowHeight(FormatRow(row));
        if (!double.IsFinite(height))
            throw new ArgumentException("The table is too large to fit on one page.");
        return height;
    }

    private DocumentPage RenderPage(int pageNumber, bool render)
    {
        var (rowIndex, rowOffset) = starts[pageNumber];
        double bottom = PageSize.Height - margin;
        double y = margin + headerHeight;
        var visual = new DrawingVisual();
        using DrawingContext context = visual.RenderOpen();
        if (render)
        {
            context.DrawRectangle(Brushes.White, null, new Rect(PageSize));
            DrawHeader(context);
        }

        while (rowIndex < rows.Count && y < bottom)
        {
            FormattedText[] cells = FormatRow(rows[rowIndex]);
            double height = RowHeight(cells);
            double part = Math.Min(height - rowOffset, bottom - y);
            if (render) DrawRow(context, cells, y, part, rowOffset);
            y += part;
            rowOffset += part;
            if (rowOffset >= height - 0.01)
            {
                rowIndex++;
                rowOffset = 0;
            }
        }

        if (pageNumber == starts.Count - 1 && !complete)
        {
            if (rowIndex >= rows.Count) complete = true;
            else starts.Add((rowIndex, rowOffset));
        }
        return render ? new DocumentPage(visual, PageSize, new Rect(PageSize), new Rect(PageSize))
                      : DocumentPage.Missing;
    }

    private FormattedText[] FormatRow(DataRowView row) => columns.Select((column, i) =>
        Format(Convert.ToString(row[column], CultureInfo.CurrentCulture) ?? "", widths[i])).ToArray();

    private static double RowHeight(FormattedText[] cells) =>
        Math.Max(24, cells.Max(cell => cell.Height + 2 * CellPadding));

    private void DrawHeader(DrawingContext context)
    {
        double x = margin;
        var pen = new Pen(Brushes.Gray, 0.5);
        for (int i = 0; i < columns.Length; i++)
        {
            Rect rect = new(x, margin, widths[i], headerHeight);
            context.DrawRectangle(Brushes.LightGray, pen, rect);
            FormattedText text = Format(headers[i], widths[i]);
            context.PushClip(new RectangleGeometry(rect));
            context.DrawText(text, new Point(x + CellPadding, margin + CellPadding));
            context.Pop();
            x += widths[i];
        }
    }

    private void DrawRow(DrawingContext context, FormattedText[] cells, double y, double height, double offset)
    {
        double x = margin;
        var pen = new Pen(Brushes.LightGray, 0.5);
        for (int i = 0; i < cells.Length; i++)
        {
            Rect rect = new(x, y, widths[i], height);
            context.DrawRectangle(Brushes.White, pen, rect);
            context.PushClip(new RectangleGeometry(rect));
            context.DrawText(cells[i], new Point(x + CellPadding, y + CellPadding - offset));
            context.Pop();
            x += widths[i];
        }
    }

    private static FormattedText Format(string text, double width)
    {
        var formatted = new FormattedText(text.Length == 0 ? " " : text,
            CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), FontSize, Brushes.Black, 1);
        formatted.Trimming = TextTrimming.None;
        formatted.MaxTextWidth = Math.Max(1, width - 2 * CellPadding);
        return formatted;
    }
}
