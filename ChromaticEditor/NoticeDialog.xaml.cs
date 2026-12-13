using System.Windows;
using System.Windows.Controls;

namespace ChromaticEditor;

public partial class NoticeDialog : Window
{
    private MessageBoxResult result = MessageBoxResult.Cancel;

    private NoticeDialog(Window owner, string message, string title, MessageBoxButton buttons, bool recovery = false)
    {
        InitializeComponent();
        DialogTheme.Apply(owner, this);
        Title = title;
        Heading.Text = title;
        Message.Text = message;

        if (recovery)
        {
            AddButton("Later", MessageBoxResult.Cancel, isCancel: true);
            AddButton("Discard", MessageBoxResult.No);
            AddButton("Restore", MessageBoxResult.Yes, isDefault: true);
        }
        else if (buttons == MessageBoxButton.YesNoCancel)
        {
            AddButton("Cancel", MessageBoxResult.Cancel, isCancel: true);
            AddButton("Don't save", MessageBoxResult.No);
            AddButton("Save", MessageBoxResult.Yes, isDefault: true);
        }
        else if (buttons == MessageBoxButton.YesNo)
        {
            AddButton("Cancel", MessageBoxResult.No, isCancel: true);
            AddButton("Replace", MessageBoxResult.Yes, isDefault: true);
        }
        else
        {
            AddButton("OK", MessageBoxResult.OK, isDefault: true, isCancel: true);
        }
    }

    public static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons = MessageBoxButton.OK)
    {
        var dialog = new NoticeDialog(owner, message, title, buttons);
        dialog.ShowDialog();
        return dialog.result;
    }

    public static MessageBoxResult ShowRecovery(Window owner, string message)
    {
        var dialog = new NoticeDialog(owner, message, "Recover unsaved work", MessageBoxButton.YesNoCancel, recovery: true);
        dialog.ShowDialog();
        return dialog.result;
    }

    private void AddButton(string label, MessageBoxResult value, bool isDefault = false, bool isCancel = false)
    {
        var button = new Button
        {
            Content = label,
            Margin = new Thickness(8, 0, 0, 0),
            IsDefault = isDefault,
            IsCancel = isCancel,
            Style = (Style)FindResource(isDefault ? "PrimaryDialogButton" : "DialogButton")
        };
        button.Click += (_, _) => { result = value; Close(); };
        Actions.Children.Add(button);
    }
}
