using System.Windows;

namespace ChromaticTables;

public partial class ErrorDialog : Window
{
    public ErrorDialog(Window owner, string message)
    {
        InitializeComponent();
        MainWindow.ApplyDialogTheme(owner, this);
        Message.Text = message;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Close();
}
