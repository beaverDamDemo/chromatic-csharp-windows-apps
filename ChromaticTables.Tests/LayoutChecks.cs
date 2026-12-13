using System.Windows;
using System.Windows.Controls;
using ChromaticTables;

internal static class LayoutChecks
{
    public static void Run(MainWindow window, PrintPreviewWindow preview)
    {
        var root = (Grid)window.FindName("Workspace");
        var table = (DataGrid)window.FindName("TableGrid");
        var chip = (Border)window.FindName("ActiveFilterChip");
        if (chip.Visibility != Visibility.Visible ||
            !((TextBlock)window.FindName("ActiveFilterText")).Text.Contains("ali"))
            throw new Exception("The active filter is not displayed.");

        CheckLayout(root, 1076, 680);
        var sort = (TextBlock)window.FindName("SortDescription");
        sort.Text = "Sort: A ascending (1) > B descending (2)";
        sort.Visibility = Visibility.Visible;
        ((TextBlock)window.FindName("ActiveFilterText")).Text =
            "All columns: a longer filter that should remain easy to remove";
        CheckLayout(root, 626, 390);
        if (table.ActualHeight < 100)
            throw new Exception($"The table is too small at minimum window size ({table.ActualHeight}).");

        var previewRoot = (Grid)preview.Content;
        CheckLayout(previewRoot, 976, 690);
        CheckLayout(previewRoot, 676, 440);
        var updateButton = (Button)preview.FindName("UpdatePreviewButton");
        var updateBounds = updateButton.TransformToAncestor(previewRoot)
            .TransformBounds(new Rect(updateButton.RenderSize));
        if (updateBounds.Height <= 0 || updateBounds.Bottom > previewRoot.RenderSize.Height)
            throw new Exception("The update preview button is not visible at minimum window size.");

        ((Button)window.FindName("ClearFilterButton")).RaiseEvent(
            new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        if (chip.Visibility != Visibility.Collapsed || table.Items.Count != 2)
            throw new Exception("Removing the active-filter chip did not clear the filter.");
    }

    private static void CheckLayout(FrameworkElement element, int width, int height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }
}
