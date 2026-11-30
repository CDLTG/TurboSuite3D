#nullable disable
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TurboSuite.Zones.ViewModels;

namespace TurboSuite.Zones.Views
{
    public partial class TurboZonesWindow : Window
    {
        public TurboZonesWindow()
        {
            InitializeComponent();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
        }

        /// <summary>Closes the orphan-pool popup once a location is picked. Handled on the ListBox, not the
        /// item: the ListBox captures the mouse on button-down, so the button-up targets the ListBox and a
        /// per-item handler would never fire. It runs only on a real mouse-up (not the initial selection
        /// sync), and selection commits on mouse-down — so the TwoWay SelectedItem binding has already run
        /// the assignment. A Popup hosts its child in a separate window, so it is the ListBox's LOGICAL
        /// parent (ListBox → Border → Popup), walked up here.</summary>
        private void OrphanTargetItem_Click(object sender, MouseButtonEventArgs e)
        {
            DependencyObject cur = sender as DependencyObject;
            while (cur != null && !(cur is Popup))
                cur = LogicalTreeHelper.GetParent(cur);
            if (cur is Popup popup)
                popup.IsOpen = false;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void LoadNamesGrid_CurrentCellChanged(object sender, EventArgs e)
        {
            if (sender is not DataGrid grid) return;

            grid.BeginEdit();

            // Mirror the current cell's row into the VM so "Select in Project" knows which
            // circuit to target. Cell-selection mode lets us preserve in-cell editing on the
            // other columns, so we sync from CurrentCell rather than binding SelectedItem.
            if (DataContext is ZonesMainViewModel vm
                && grid.CurrentCell.Item is ZonesCircuitViewModel row)
            {
                vm.LoadNameTab.SelectedRow = row;
            }
        }

        private void ShadeNamesGrid_CurrentCellChanged(object sender, EventArgs e)
        {
            if (sender is not DataGrid grid) return;

            grid.BeginEdit();

            // Same active-row sync as the lighting grid, targeting the Shade Names tab VM.
            if (DataContext is ZonesMainViewModel vm
                && vm.ShadeNameTab != null
                && grid.CurrentCell.Item is ZonesCircuitViewModel row)
            {
                vm.ShadeNameTab.SelectedRow = row;
            }
        }

        private void LoadNamesGrid_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || sender is not DataGrid grid)
                return;

            e.Handled = true;

            // Commit the current edit
            grid.CommitEdit(DataGridEditingUnit.Cell, true);
            grid.CommitEdit(DataGridEditingUnit.Row, true);

            // Move to the next row in the same column
            var currentCell = grid.CurrentCell;
            int currentIndex = grid.Items.IndexOf(currentCell.Item);
            if (currentIndex < 0 || currentIndex >= grid.Items.Count - 1)
                return;

            var nextItem = grid.Items[currentIndex + 1];
            grid.CurrentCell = new DataGridCellInfo(nextItem, currentCell.Column);
            grid.SelectedCells.Clear();
            grid.SelectedCells.Add(grid.CurrentCell);
            grid.ScrollIntoView(nextItem, currentCell.Column);
        }
    }

    public class DimmingTypeToColorConverter : IValueConverter
    {
        private static readonly SolidColorBrush ELVBrush = new SolidColorBrush(Color.FromRgb(0x8F, 0xAD, 0xD6));
        private static readonly SolidColorBrush ZeroTenBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xA8, 0x70));
        // The 20 A 0-10V/switching module the allocator swaps in for a 4T5 with a >5 A load: a darker shade
        // of the 0-10V orange, so it reads as "the same module, heavier".
        private static readonly SolidColorBrush ZeroTen20ABrush = new SolidColorBrush(Color.FromRgb(0xC0, 0x78, 0x30));
        private static readonly SolidColorBrush RelayBrush = new SolidColorBrush(Color.FromRgb(0x7C, 0xC4, 0xA0));
        private static readonly SolidColorBrush DaliBrush = new SolidColorBrush(Color.FromRgb(0x95, 0x75, 0xCD));
        private static readonly SolidColorBrush UnknownBrush = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99));

        // Color is keyed off the actual module part number so a 0-10V module used for Relay
        // (LQSE-4T5) still reads as orange, while a dedicated switching module (LQSE-4S8) is green.
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string pn = (value as string)?.ToUpperInvariant() ?? "";

            // 20 A 0-10V / switching module (LQSE-4T20). Doesn't contain "4T5", so order isn't load-bearing.
            if (pn.Contains("4T20"))
                return ZeroTen20ABrush;

            // 0-10V / universal-dimming modules
            if (pn.Contains("4T5") || pn.Contains("DIMFLV") || pn.Contains("0-10V"))
                return ZeroTenBrush;

            // Switching / relay modules
            if (pn.Contains("4S8") || pn.Contains("HSW") || pn.Equals("RELAY"))
                return RelayBrush;

            // ELV / adaptive modules
            if (pn.Contains("4A5") || pn.Contains("DIMU") || pn.Equals("ELV"))
                return ELVBrush;

            // DALI DIN module (LQSE2-1DALUNV-D) — pastel purple, distinct from the dimming-type colors
            if (pn.Contains("DAL"))
                return DaliBrush;

            return UnknownBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class EmptySlotsToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is int count && count > 0)
                return Visibility.Visible;
            return Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class IntToRangeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is int count && count > 0)
                return Enumerable.Range(0, count).Cast<object>().ToArray();
            return Array.Empty<object>();
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class InverseBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b && b)
                return Visibility.Collapsed;
            return Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class PercentToWidthConverter : IValueConverter
    {
        private const double MaxWidth = 164.0;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is double percent)
                return Math.Max(0, Math.Min(percent, 1.0)) * MaxWidth;
            return 0.0;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class BoolToRedForegroundConverter : IValueConverter
    {
        private static readonly System.Windows.Media.SolidColorBrush RedBrush =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xCC, 0x00, 0x00));
        private static readonly System.Windows.Media.SolidColorBrush DefaultBrush =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x33, 0x33, 0x33));

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool b && b ? RedBrush : DefaultBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
