using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace ChromaticEditor;

public partial class PageSetupDialog : Window
{
    internal PageSetupSettings? SelectedSettings { get; private set; }

    internal PageSetupDialog(Window owner, PageSetupSettings settings)
    {
        InitializeComponent();
        DialogTheme.Apply(owner, this);
        PaperSizeBox.SelectedValue = settings.Paper.ToString();
        PortraitBox.IsChecked = !settings.Landscape;
        LandscapeBox.IsChecked = settings.Landscape;
        LeftMarginBox.Text = Format(settings.LeftMargin);
        TopMarginBox.Text = Format(settings.TopMargin);
        RightMarginBox.Text = Format(settings.RightMargin);
        BottomMarginBox.Text = Format(settings.BottomMargin);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (PaperSizeBox.SelectedValue is not string paperText ||
            !Enum.TryParse(paperText, out PaperKind paper) ||
            !TryReadMargin(LeftMarginBox, "left", out double left) ||
            !TryReadMargin(TopMarginBox, "top", out double top) ||
            !TryReadMargin(RightMarginBox, "right", out double right) ||
            !TryReadMargin(BottomMarginBox, "bottom", out double bottom))
            return;

        var settings = new PageSetupSettings(
            paper, LandscapeBox.IsChecked == true, left, top, right, bottom);
        Size pageSize = settings.PageSize;
        if (settings.PagePadding.Left + settings.PagePadding.Right >= pageSize.Width ||
            settings.PagePadding.Top + settings.PagePadding.Bottom >= pageSize.Height)
        {
            NoticeDialog.Show(this, "The margins are too large for the selected paper size.", "Invalid margins");
            return;
        }
        SelectedSettings = settings;
        DialogResult = true;
    }

    private bool TryReadMargin(TextBox box, string name, out double value)
    {
        if (!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
            !double.IsFinite(value) || value < 0 || value > 5)
        {
            NoticeDialog.Show(this, $"Enter a {name} margin between 0 and 5 inches.", "Invalid margin");
            box.Focus();
            box.SelectAll();
            return false;
        }
        return true;
    }

    private static string Format(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);
}
