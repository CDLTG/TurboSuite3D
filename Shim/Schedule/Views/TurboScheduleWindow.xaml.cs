#nullable disable
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using TurboSuite.Schedule.Models;
using TurboSuite.Schedule.ViewModels;
using TurboSuite.Shared.Helpers;

namespace TurboSuite.Schedule.Views
{
    public partial class TurboScheduleWindow : Window
    {
        public TurboScheduleWindow()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        // The window opens with SizeToContent=Height so its initial height fits the form exactly (no
        // dead band). Once laid out, lock that as the minimum height and switch to manual sizing so the
        // user can grow it vertically — the stretch (*) body/column rows then absorb the extra height
        // (acceptable whitespace at the bottom of the columns) while Notes + the action bar stay anchored.
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            MinHeight = ActualHeight;
            SizeToContent = SizeToContent.Manual;

            // A non-empty Sync report is surfaced in a dialog the View owns (Core stays dialog-free).
            if (DataContext is ScheduleMainViewModel vm)
                vm.ReportRequested += OnReportRequested;

            // WindowStartupLocation="CenterScreen" positions the window before SizeToContent="Height"
            // has resolved the final height, so it lands too high. Re-center against the work area now
            // that ActualWidth/Height are known.
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - ActualWidth) / 2;
            Top = area.Top + (area.Height - ActualHeight) / 2;
        }

        // The Data Sheet URL list editor grows a line per URL (to its 5-line cap). The window sized itself
        // to the form once at load and is manual after, so a taller editor — typed, pasted, or a page
        // with more URLs — would push the Identity column's Catalog rows under the bottom edge. Re-fit to
        // content, grow-only: a window the user stretched keeps its height, and removing lines leaves
        // whitespace rather than shrinking it. Deferred so the editor's new height is laid out first.
        private void ListEditor_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.HeightChanged || !IsLoaded || SizeToContent != SizeToContent.Manual)
                return;
            Dispatcher.BeginInvoke(new System.Action(GrowToFitContent), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // The list editor's ↗ / 🔒 glyphs are overlaid at the box's right edge, where the vertical scroll bar
        // appears once the list passes five lines. While it shows, step them left by its width; otherwise
        // keep the 4px inset that lines them up with the single-line URL field's glyph above. ScrollChanged
        // fires on every extent/viewport change, so adding or removing a line toggles it.
        private void ListEditor_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (sender is not FrameworkElement box || box.Parent is not Panel panel)
                return;
            bool overflow = e.ExtentHeight > e.ViewportHeight + 0.5;
            double right = 4 + (overflow ? SystemParameters.VerticalScrollBarWidth : 0);
            foreach (UIElement child in panel.Children)
            {
                if (child is FrameworkElement overlay && Equals(overlay.Tag, "RightOverlay"))
                    overlay.Margin = new Thickness(0, overlay.Margin.Top, right, 0);
            }
        }

        private void GrowToFitContent()
        {
            if (!IsLoaded || SizeToContent != SizeToContent.Manual || WindowState != WindowState.Normal)
                return;
            double current = ActualHeight;
            SizeToContent = SizeToContent.Height;
            UpdateLayout();
            double fit = ActualHeight;
            SizeToContent = SizeToContent.Manual;
            if (fit < current)
                Height = current;
        }

        // Sync report dialog — unmatched Type Marks, ignored columns, skipped/warned cells. Shown only
        // when the report has content; the status line already carries the one-line summary.
        private void OnReportRequested(string title, string body)
        {
            MessageBox.Show(this, body, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private bool _forceClosing;

        /// <summary>Close without the unsaved-edits prompt, discarding them. Used by
        /// <c>ModelessWindowGuard</c> on project close / after a sync, which has already asked the user
        /// (and a deferred async save must never run against a closing document).</summary>
        public void ForceClose()
        {
            _forceClosing = true;
            Close();
        }

        // Close-time guard: prompt when dirty. Yes saves (async) and keeps the window open so the
        // user closes again once clean; No discards by closing; Cancel keeps the window open.
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_forceClosing || DataContext is not ScheduleMainViewModel vm || !vm.HasUnsavedChanges)
                return;

            var choice = MessageBox.Show(
                $"Unsaved changes on {vm.DirtyCount} type(s).\n\nSave them before closing?",
                "TurboSchedule",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning);

            if (choice == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
            }
            else if (choice == MessageBoxResult.Yes)
            {
                e.Cancel = true; // let the async save finish; closing again will be clean
                if (vm.SaveCommand.CanExecute(null))
                    vm.SaveCommand.Execute(null);
            }
            // No → fall through and close, discarding edits.
        }

        // Esc closes the window (matching TurboZones/TurboNumber). The dirty-guard in Window_Closing
        // still runs, so an Esc with unsaved edits prompts Save/Discard/Cancel rather than losing work.
        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
        }

        // Discard wipes all unsaved edits straight from the ViewModel — they were never committed to
        // the model, so Revit's Undo can't bring them back. Confirm before firing (the button is only
        // enabled when dirty, so DirtyCount is always > 0 here).
        private void DiscardButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ScheduleMainViewModel vm || !vm.DiscardCommand.CanExecute(null))
                return;

            var choice = MessageBox.Show(
                $"Discard unsaved changes on {vm.DirtyCount} type(s)?\n\nThis can't be undone.",
                "TurboSchedule",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning,
                MessageBoxResult.Cancel);

            if (choice == MessageBoxResult.OK && vm.DiscardCommand.CanExecute(null))
                vm.DiscardCommand.Execute(null);
        }

        // Footer Close — routes through Window_Closing, so unsaved edits still prompt Save/Discard/Cancel.
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            e.Handled = true;
        }

        // The ↗ glyph on a URL field opens the value via ShellExecute, matching native Revit: a
        // filesystem path (local drive or UNC) is handed to its registered handler (e.g. the default
        // PDF viewer), a web URL goes to the browser. Only a bare web host (no scheme, not a path)
        // gets https:// prepended. A malformed target is swallowed rather than thrown at the user.
        // A list value (Data Sheet URL: "a | b | c") opens every entry, in order; SheetListText also
        // strips Explorer's "Copy as path" quotes from each.
        private void UrlGlyph_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if ((sender as FrameworkElement)?.DataContext is not SpecField field)
                return;

            foreach (var entry in SheetListText.Split(field.Value))
            {
                // A local drive path, a UNC share, or anything already carrying a scheme (http://,
                // file://, …) is passed through untouched. Only a scheme-less, non-rooted value —
                // a bare web host like "lutron.com/spec.pdf" — gets https:// so the browser accepts it.
                var target = entry;
                bool isFilePath = target.StartsWith(@"\\") || Path.IsPathRooted(target);
                bool hasScheme = target.Contains("://");
                if (!isFilePath && !hasScheme)
                    target = "https://" + target;

                try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
                catch { /* malformed/unsupported target — ignore */ }
            }
        }
    }
}
