using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using TurboSuite.Docs.ViewModels;

namespace TurboSuite.Docs.Views;

public partial class TurboDocsWindow : Window
{
    public TurboDocsWindow()
    {
        InitializeComponent();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;

        // Esc closes the drawer first; with it closed, Esc closes the window (saving via Closing).
        if (DataContext is DocsViewModel { IsDocsInfoOpen: true } vm)
            vm.CloseDocsInfoCommand.Execute(null);
        else
            Close();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    // Every close path (Close button, Esc, the title-bar ✕, Alt+F4) saves here: the pending Project
    // Information write, then the per-user settings. Still inside ShowDialog, so still in API context.
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (DataContext is DocsViewModel vm)
            vm.SaveOnClose();
    }
}
