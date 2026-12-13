using System.ComponentModel;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ChromaticEditor;

public partial class MainWindow
{
    private PageSetupSettings pageSetup = PageSetupSettings.Default;

    private void ShowPageSetup()
    {
        var dialog = new PageSetupDialog(this, pageSetup);
        if (dialog.ShowDialog() == true && dialog.SelectedSettings is not null)
            pageSetup = dialog.SelectedSettings;
    }

    private void PrintActiveDocument()
    {
        if (activeDocument is null) return;

        try
        {
            Size pageSize = pageSetup.PageSize;
            var printDialog = new PrintDialog
            {
                PrintTicket = new PrintTicket
                {
                    PageMediaSize = new PageMediaSize(pageSize.Width, pageSize.Height),
                    PageOrientation = pageSetup.Landscape
                        ? PageOrientation.Landscape : PageOrientation.Portrait
                }
            };
            if (printDialog.ShowDialog() != true) return;

            FlowDocument document = CreatePrintDocument(activeDocument);
            IDocumentPaginatorSource source = document;
            source.DocumentPaginator.PageSize = pageSize;
            string title = activeDocument.FilePath is null
                ? "Untitled" : Path.GetFileName(activeDocument.FilePath);
            printDialog.PrintDocument(source.DocumentPaginator, title);
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException or
                                  ArgumentException or Win32Exception)
        {
            NoticeDialog.Show(this, $"Could not print the document:\n{ex.Message}", "Print failed");
        }
    }

    private FlowDocument CreatePrintDocument(EditorDocument source)
    {
        string normalized = source.Editor.Text.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = normalized.Split('\n');
        var paragraph = new Paragraph { Margin = new Thickness(0) };
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) paragraph.Inlines.Add(new LineBreak());
            paragraph.Inlines.Add(new Run(lines[i]));
        }

        Size pageSize = pageSetup.PageSize;
        var document = new FlowDocument(paragraph)
        {
            FontFamily = source.Editor.FontFamily,
            FontSize = source.Editor.FontSize,
            Foreground = Brushes.Black,
            Background = Brushes.White,
            PageWidth = pageSize.Width,
            PageHeight = pageSize.Height,
            PagePadding = pageSetup.PagePadding
        };
        return document;
    }
}
