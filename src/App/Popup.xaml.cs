using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Everytab.Core;
using Microsoft.Win32;

namespace Everytab
{
    public partial class Popup : Window
    {
        private const double ColumnWidth = 340, RowHeight = 26;

        private readonly ChromeHub _chrome;
        private readonly ChromeTabReader _reader;
        private readonly ExplorerSource _explorer;
        private readonly TreeState _tree = new TreeState();
        private List<WindowInfo> _windows = new List<WindowInfo>();
        private List<ExplorerTab> _explorerTabs = new List<ExplorerTab>();
        private List<SeenTab> _seenTabs = new List<SeenTab>();
        private List<List<CardView>> _columns = new List<List<CardView>>();
        private int _columnCount = 3;
        private RowView? _selected;
        private bool _userMoved;
        private bool _opening;
        private bool _light;

        internal Popup(ChromeHub chrome, ChromeTabReader reader, ExplorerSource explorer)
        {
            InitializeComponent();
            _chrome = chrome;
            _reader = reader;
            _explorer = explorer;
            _chrome.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) Rebuild(); }));
            Query.TextChanged += (s, e) => { _userMoved = false; Rebuild(); };
            PreviewKeyDown += OnKey;
            Deactivated += (s, e) => { if (!_opening) Hide(); };
            Columns.MouseLeftButtonUp += OnClick;
        }

        public void Toggle()
        {
            if (IsVisible) Hide(); else ShowNow();
        }

        public void ShowNow()
        {
            _opening = false;
            _userMoved = false;
            _tree.ShowAll.Clear();
            ApplyTheme();
            _windows = WindowSource.List();
            Query.Clear();
            FitToMonitor();
            Rebuild();
            Show();
            Activate();
            Query.Focus();
            // Show what we already know at once, then fill in the answers as they arrive.
            _ = RefreshExplorerAsync();
            _ = RefreshChromeAsync();
        }

        /// <summary>Reads the open Chrome windows once at startup, in case they are minimized later.</summary>
        public void LearnTabs()
        {
            _windows = WindowSource.List();
            _ = RefreshChromeAsync();
        }

        private async Task RefreshChromeAsync()
        {
            try
            {
                _seenTabs = await _reader.ListAsync(_windows);
                if (IsVisible) Rebuild();
            }
            catch (Exception e) { Log.Write("Chrome tabs: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8")); }
        }

        private async Task RefreshExplorerAsync()
        {
            try
            {
                _explorerTabs = await _explorer.ListAsync();
                if (IsVisible) Rebuild();
            }
            catch (Exception e) { Log.Write("Explorer tabs: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8")); }
        }

        private Overview BuildOverview() =>
            CardBuilder.Build(Assembler.Build(_windows, _chrome.Profiles, _explorerTabs, _seenTabs), Query.Text, _tree);

        private void Rebuild()
        {
            var keep = _userMoved ? _selected?.Identity : null;
            var overview = BuildOverview();
            bool searching = !string.IsNullOrWhiteSpace(Query.Text);
            _columns = CardBuilder.Arrange(overview.Cards, _columnCount)
                .Select(column => column.Select(card => new CardView(card, _light, searching)).ToList()).ToList();
            Columns.ItemsSource = _columns;

            var rows = AllRows().ToList();
            Select(rows.FirstOrDefault(r => r.Identity == keep)
                ?? rows.FirstOrDefault(r => r.Tree.Item != null && r.Tree.Item.Id == overview.SuggestedId)
                ?? rows.FirstOrDefault());

            Hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Status.Text = overview.Cards.Count == 0 ? "Nothing matches"
                : overview.WindowCount + " windows, " + overview.TabCount + " tabs";
        }

        private IEnumerable<RowView> AllRows() => _columns.SelectMany(RowsIn);

        private static IEnumerable<RowView> RowsIn(List<CardView> column) =>
            column.SelectMany(c => c.Rows).Where(r => r.CanSelect);

        private void Select(RowView? row)
        {
            if (_selected != null) _selected.IsSelected = false;
            _selected = row;
            if (row == null) return;
            row.IsSelected = true;
            // Wait for layout: after a rebuild the row is not on screen yet.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_selected != row || !(FindRow(Columns, row) is FrameworkElement element)) return;
                bool first = _columns.SelectMany(c => c).Any(c => c.Rows.Count > 0 && c.Rows[0] == row);
                double above = first ? 44 : 0; // reveal the card's header as well
                element.BringIntoView(new Rect(0, -above, element.ActualWidth, element.ActualHeight + above));
            }));
        }

        private static FrameworkElement? FindRow(DependencyObject parent, RowView row)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is FrameworkElement e)
                {
                    if (Equals(e.Tag, "Row"))
                    {
                        if (e.DataContext == row) return e;
                        continue;
                    }
                    if (e.DataContext is CardView card && !card.Rows.Contains(row)) continue;
                }
                if (FindRow(child, row) is FrameworkElement found) return found;
            }
            return null;
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            switch (e.Key)
            {
                case Key.Escape: Hide(); break;
                case Key.Down: MoveInColumn(1); break;
                case Key.Up: MoveInColumn(-1); break;
                case Key.Left: MoveColumn(-1); break;
                case Key.Right: MoveColumn(1); break;
                case Key.Tab: MoveCard(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); break;
                case Key.Enter: if (_selected != null) Use(_selected); break;
                case Key.W when ctrl: if (_selected?.Tree.Item is Item item) _ = CloseAsync(item); break;
                default: return;
            }
            e.Handled = true;
        }

        private void OnClick(object sender, MouseButtonEventArgs e)
        {
            for (var at = e.OriginalSource as DependencyObject; at is Visual && at != Columns; at = VisualTreeHelper.GetParent(at))
            {
                if (!(at is FrameworkElement element)) continue;
                if (Equals(element.Tag, "Row") && element.DataContext is RowView row) { Use(row); return; }
                if (Equals(element.Tag, "Header") && element.DataContext is CardView card) { ToggleCollapsed(card.Key); return; }
            }
        }

        private void Use(RowView row)
        {
            switch (row.Tree.Kind)
            {
                case RowKind.Item: _ = OpenAsync(row.Tree.Item!); break;
                case RowKind.Window: ToggleCollapsed(row.Tree.Key); break;
                case RowKind.More:
                    // Continue from the last visible row, which is where the new ones appear.
                    var rows = AllRows().ToList();
                    int at = rows.IndexOf(row);
                    if (at > 0) MoveTo(rows[at - 1]);
                    _tree.ShowAll.Add(row.Tree.Key);
                    Rebuild();
                    break;
            }
        }

        private void ToggleCollapsed(string key)
        {
            if (!_tree.Collapsed.Remove(key)) _tree.Collapsed.Add(key);
            Rebuild();
        }

        private void MoveTo(RowView row)
        {
            _userMoved = true;
            Select(row);
        }

        private int CurrentColumn => _columns.FindIndex(c => _selected != null && RowsIn(c).Contains(_selected));

        private void MoveInColumn(int by)
        {
            int column = CurrentColumn;
            if (column < 0) return;
            var rows = RowsIn(_columns[column]).ToList();
            MoveTo(rows[(rows.IndexOf(_selected!) + by + rows.Count) % rows.Count]);
        }

        /// <summary>Moves sideways to whichever row is level with the current one.</summary>
        private void MoveColumn(int direction)
        {
            int column = CurrentColumn;
            if (column < 0 || !(FindRow(Columns, _selected!) is FrameworkElement from)) return;
            double y = HeightOf(from);
            for (int next = column + direction; next >= 0 && next < _columns.Count; next += direction)
            {
                var nearest = RowsIn(_columns[next])
                    .Select(r => new { Row = r, Element = FindRow(Columns, r) })
                    .Where(r => r.Element != null)
                    .OrderBy(r => Math.Abs(HeightOf(r.Element!) - y)).FirstOrDefault();
                if (nearest == null) continue; // every card in that column is collapsed
                MoveTo(nearest.Row);
                return;
            }
        }

        private double HeightOf(FrameworkElement element) => element.TranslatePoint(new Point(), Columns).Y;

        private void MoveCard(int direction)
        {
            var cards = _columns.SelectMany(c => c).Where(c => c.Rows.Any(r => r.CanSelect)).ToList();
            if (cards.Count == 0) return;
            int at = cards.FindIndex(c => _selected != null && c.Rows.Contains(_selected));
            MoveTo(cards[(at + direction + cards.Count) % cards.Count].Rows.First(r => r.CanSelect));
        }

        private async Task OpenAsync(Item item)
        {
            if (_opening) return;
            // Stay in front until the target is: only the foreground app may hand focus over.
            _opening = true;
            try
            {
                var window = new IntPtr(item.WindowHandle);
                switch (item.Kind)
                {
                    case ItemKind.Window:
                        Native.BringForward(window);
                        break;
                    case ItemKind.ExplorerTab:
                        await ConfirmAsync(_explorer.ActivateAsync(item.Explorer!), "Explorer");
                        break;
                    case ItemKind.SeenTab:
                        Native.BringForward(window);
                        await ConfirmAsync(_reader.ActivateAsync(item.Seen!), "Chrome");
                        break;
                    case ItemKind.ChromeTab:
                        Native.AllowSetForegroundWindow(-1);
                        bool ok = await _chrome.ActivateAsync(item.ProfileId, item.ChromeTabId);
                        if (!ok) Log.Write("Chrome did not confirm the tab switch");
                        if (item.WindowHandle != 0) Native.BringForward(window);
                        else await WaitForOtherForeground();
                        break;
                }
            }
            catch (Exception e) { Log.Write("Open failed: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8")); }
            finally
            {
                Hide();
                _opening = false;
            }
        }

        /// <summary>The other app may hang; never leave the pop-up stuck on screen because of it.</summary>
        private static async Task ConfirmAsync(Task<bool> switching, string app)
        {
            if (await Task.WhenAny(switching, Task.Delay(2000)) != switching || !await switching)
                Log.Write(app + " tab could not be confirmed");
        }

        private async Task WaitForOtherForeground()
        {
            var own = new WindowInteropHelper(this).Handle;
            for (int i = 0; i < 15 && Native.GetForegroundWindow() == own; i++) await Task.Delay(20);
        }

        private async Task CloseAsync(Item item)
        {
            if (item.Kind == ItemKind.ChromeTab)
            {
                await _chrome.CloseAsync(item.ProfileId, item.ChromeTabId); // the list updates when Chrome reports back
            }
            else if (item.Kind == ItemKind.Window)
            {
                // A polite request: the app can still ask about unsaved work.
                Native.PostMessage(new IntPtr(item.WindowHandle), Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                await Task.Delay(300);
                _windows = WindowSource.List();
                if (IsVisible) Rebuild();
            }
            else Status.Text = "Closing single tabs is not supported yet, only windows";
        }

        /// <summary>Sizes the pop-up to its content and centres it on the monitor with the mouse.</summary>
        private void FitToMonitor()
        {
            var handle = new WindowInteropHelper(this).EnsureHandle();
            Native.GetCursorPos(out var cursor);
            var info = new Native.MONITORINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MONITORINFO)) };
            Native.GetMonitorInfo(Native.MonitorFromPoint(cursor, 2 /* nearest */), ref info);
            var work = info.Work;
            const uint flags = Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE;
            // Move first: another monitor may use different scaling.
            Native.SetWindowPos(handle, IntPtr.Zero, work.Left, work.Top, 0, 0, flags);
            double scale = Math.Max(96, Native.GetDpiForWindow(handle)) / 96.0;
            double maxWidth = (work.Right - work.Left) / scale * 0.92, maxHeight = (work.Bottom - work.Top) / scale * 0.85;

            var cards = BuildOverview().Cards;
            int wanted = Math.Min(4, Math.Max(2, cards.Count));
            _columnCount = Math.Max(1, Math.Min(wanted, (int)(maxWidth / ColumnWidth)));
            Resources["ColumnCount"] = _columnCount;
            double tallest = CardBuilder.Arrange(cards, _columnCount).Max(c => c.Sum(card => card.Rows.Count * RowHeight + 56));
            Width = _columnCount * ColumnWidth + 16;
            Height = Math.Min(maxHeight, Math.Max(360, tallest + 110));

            Native.GetWindowRect(handle, out var size);
            Native.SetWindowPos(handle, IntPtr.Zero,
                work.Left + (work.Right - work.Left - (size.Right - size.Left)) / 2,
                work.Top + (work.Bottom - work.Top - (size.Bottom - size.Top)) / 2, 0, 0, flags);
        }

        private void ApplyTheme()
        {
            _light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is int value && value != 0;
            void Set(string key, string lightColor, string darkColor) =>
                Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_light ? lightColor : darkColor));
            Set("Back", "#FBFBFB", "#202020");
            Set("Text", "#1B1B1B", "#F3F3F3");
            Set("Dim", "#666666", "#A0A0A0");
            Set("Line", "#DDDDDD", "#3A3A3A");
            Set("Selected", "#CFE0FB", "#3D4B5E");
            Set("Hover", "#14000000", "#14FFFFFF");

            var handle = new WindowInteropHelper(this).EnsureHandle();
            int dark = _light ? 0 : 1, round = 2;
            Native.DwmSetWindowAttribute(handle, Native.DWMWA_DARK_MODE, ref dark, 4);
            Native.DwmSetWindowAttribute(handle, Native.DWMWA_CORNERS, ref round, 4);
        }
    }
}
