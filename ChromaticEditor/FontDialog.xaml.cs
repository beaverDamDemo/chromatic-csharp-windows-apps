using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ChromaticEditor;

public partial class FontDialog : Window
{
    public string SelectedFont { get; private set; }
    public double SelectedSize { get; private set; }

    public FontDialog(Window owner, string font, double size)
    {
        InitializeComponent();
        DialogTheme.Apply(owner, this);
        SelectedFont = font;
        SelectedSize = size;
        FontChoice.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source)
            .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();
        FontChoice.SelectedItem = font;
        SizeBox.Text = size.ToString(CultureInfo.CurrentCulture);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (FontChoice.SelectedItem is not string font ||
            !double.TryParse(SizeBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double size) ||
            !double.IsFinite(size) || size < 8 || size > 72)
        {
            NoticeDialog.Show(this, "Select a font and enter a size between 8 and 72.", "Invalid font");
            return;
        }
        SelectedFont = font;
        SelectedSize = size;
        DialogResult = true;
    }
}
