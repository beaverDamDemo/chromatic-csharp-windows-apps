using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ChromaticTables;

internal sealed class PrintLayoutPaginator : DocumentPaginator, IDocumentPaginatorSource
{
    private const double TextBand = 20;
    private readonly TablePrintPaginator content;
    private readonly Size pageSize;
    private readonly double margin;
    private readonly string header;
    private readonly string footer;
    private readonly double topBand;
    private readonly double bottomBand;
    private readonly double scale;

    public PrintLayoutPaginator(TablePrintPaginator content, Size pageSize, double margin,
        string header, string footer, bool fitOnePage)
    {
        this.content = content;
        this.pageSize = pageSize;
        this.margin = margin;
        this.header = header;
        this.footer = footer;
        topBand = header.Length == 0 ? 0 : TextBand;
        bottomBand = footer.Length == 0 ? 0 : TextBand;
        double bodyHeight = pageSize.Height - topBand - bottomBand;
        if (bodyHeight - 2 * margin < 80 || bodyHeight < content.MinimumPageHeight)
            throw new ArgumentException("The page is too small for the margins and header or footer.");
        content.PageSize = new Size(pageSize.Width, bodyHeight);
        if (fitOnePage)
        {
            double contentHeight = content.MeasureContentHeight();
            scale = Math.Min(1, (bodyHeight - 2 * margin) / (contentHeight + 1));
            content.PageSize = new Size(pageSize.Width, contentHeight + 2 * margin + 1);
        }
        else scale = 1;
    }

    public override bool IsPageCountValid => content.IsPageCountValid;
    public override int PageCount => content.PageCount;
    public override Size PageSize { get => pageSize; set => throw new NotSupportedException(); }
    public override IDocumentPaginatorSource Source => this;
    DocumentPaginator IDocumentPaginatorSource.DocumentPaginator => this;
    public override void ComputePageCount() => content.ComputePageCount();

    public override DocumentPage GetPage(int pageNumber)
    {
        DocumentPage inner = content.GetPage(pageNumber);
        if (inner == DocumentPage.Missing) return inner;
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(pageSize));
            double x = margin * (1 - scale);
            double y = topBand + margin * (1 - scale);
            context.DrawRectangle(new VisualBrush(inner.Visual), null,
                new Rect(x, y, inner.Size.Width * scale, inner.Size.Height * scale));
            DrawText(context, header, pageNumber, margin);
            DrawText(context, footer, pageNumber, pageSize.Height - margin - bottomBand);
        }
        return new DocumentPage(visual, pageSize, new Rect(pageSize), new Rect(pageSize));
    }

    private void DrawText(DrawingContext context, string value, int pageNumber, double y)
    {
        if (value.Length == 0) return;
        string text = value.Replace("{page}", (pageNumber + 1).ToString(CultureInfo.CurrentCulture),
            StringComparison.OrdinalIgnoreCase);
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10, Brushes.Black, 1)
        {
            MaxTextWidth = pageSize.Width - 2 * margin,
            MaxTextHeight = TextBand,
            Trimming = TextTrimming.CharacterEllipsis
        };
        context.DrawText(formatted, new Point(margin, y));
    }
}

internal sealed class PageRangePaginator : DocumentPaginator, IDocumentPaginatorSource
{
    private readonly DocumentPaginator source;
    private readonly int first;
    private readonly int count;

    public PageRangePaginator(DocumentPaginator source, int first, int last)
    {
        this.source = source;
        source.ComputePageCount();
        if (first < 1 || last < first || last > source.PageCount)
            throw new ArgumentOutOfRangeException(nameof(first), "The page range is outside the document.");
        this.first = first - 1;
        count = last - first + 1;
    }

    public override bool IsPageCountValid => true;
    public override int PageCount => count;
    public override Size PageSize { get => source.PageSize; set => throw new NotSupportedException(); }
    public override IDocumentPaginatorSource Source => this;
    DocumentPaginator IDocumentPaginatorSource.DocumentPaginator => this;
    public override DocumentPage GetPage(int pageNumber) =>
        pageNumber < 0 || pageNumber >= count ? DocumentPage.Missing : source.GetPage(first + pageNumber);
}
