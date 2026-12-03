using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace TurboSuite.Docs.Views;

/// <summary>The left slide-over Docs Information drawer; all state and commands live on
/// <see cref="ViewModels.DocsViewModel"/>.</summary>
public partial class DocsInfoDrawer : UserControl
{
    public DocsInfoDrawer()
    {
        InitializeComponent();
    }

    // The stock DatePicker template sets its inner PART_TextBox to VerticalContentAlignment="Stretch",
    // which leaves the date riding high in a 24 px box. Neither the DatePicker's own
    // VerticalContentAlignment nor a style can override a template-set value; a local value can.
    private void DatePicker_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is DatePicker picker
            && picker.Template?.FindName("PART_TextBox", picker) is DatePickerTextBox textBox)
            textBox.VerticalContentAlignment = VerticalAlignment.Center;
    }
}
