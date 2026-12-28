using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Tabhop.Core;
using Microsoft.Win32;

namespace Tabhop
{
    public partial class Popup : Window
    {
        private const double ColumnWidth = 340, RowHeight = 26;

        private readonly ChromeTabReader _reader;
        private readonly ExplorerSource _explorer;
        private readonly TreeState _tree = new TreeState();
        private List<WindowInfo> _windows = new List<WindowInfo>();
        private List<ExplorerTab> _explorerTabs = new List<ExplorerTab>();
        private List<SeenTab> _chromeTabs = new List<SeenTab>();
        private List<List<CardView>> _columns = new List<List<CardView>>();
        private int _columnCount = 3;
        private string _shown = ""; // what is on screen now, to skip redrawing the same thing
        private RowView? _selected;
        private bool _userMoved;
        private bool _opening;
        private bool _preparing;
        private bool _light;
        private Native.RECT _screen;
        private double _scale = 1;
        private Placement _opened; // in pixels, as is _screen

        internal Popup(ChromeTabReader reader, ExplorerSource explorer)
        {
            InitializeComponent();
            _reader = reader;
            _explorer = explorer;
            Query.TextChanged += (s, e) => { _userMoved = false; if (IsVisible) Rebuild(); };
            PreviewKeyDown += OnKey;
            Deactivated += (s, e) => { if (!_opening) Hide(); };
            Columns.MouseLeftButtonUp += OnClick;
        }

        public void Toggle()
        {
            if (IsVisible && !_preparing) Hide(); else ShowNow();
        }

        public void ShowNow()
        {
            var clock = Stopwatch.StartNew();
            EndPreparing();
            var inFront = Native.GetForegroundWindow();
            _opening = false;
            _userMoved = false;
            _tree.ShowAll.Clear();
            ApplyTheme();
            _windows = WindowSource.List();
            _chromeTabs = _reader.Known;
            long listed = clock.ElapsedMilliseconds;
            Query.Clear();
            Select(null); // start from the suggested row again
            var overview = BuildOverview();
            FitToMonitor(overview.Cards);
            Rebuild(overview);
            long prepared = clock.ElapsedMilliseconds;
            Show();
            Activate();
            Query.Focus();
            // "Loaded" work runs right after the first drawing.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Log.Write("Opened in " + clock.ElapsedMilliseconds
                + " ms (windows " + listed + ", layout " + (prepared - listed) + ", drawing " + (clock.ElapsedMilliseconds - prepared) + ")")));
            // Show what we already know at once, then fill in the answers as they arrive.
            _ = RefreshExplorerAsync();
            _ = RefreshChromeAsync(inFront);
        }

        /// <summary>
        /// Gets everything ready at startup: reads the open Chrome windows, in case they are minimized
        /// later, and draws the pop-up once out of sight, because the first drawing is by far the slowest.
        /// </summary>
        public async void Prepare()
        {
            try
            {
                await Task.WhenAll(LearnTabs(), RefreshExplorerAsync());
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                if (IsVisible) return; // already opened by hand
                var clock = Stopwatch.StartNew();
                ApplyTheme();
                var overview = BuildOverview();
                FitToMonitor(overview.Cards);
                Rebuild(overview);
                if (!Cloak(true)) return; // it would flash on screen
                _preparing = true;
                ShowActivated = false;
                Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); // after the drawing
                if (!_preparing) return; // opened by hand in the meantime
                EndPreparing();
                Log.Write("Prepared in " + clock.ElapsedMilliseconds + " ms");
            }
            catch (Exception e)
            {
                EndPreparing();
                Log.Write("Preparing: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8"));
            }
        }

        private void EndPreparing()
        {
            if (!_preparing) return;
            _preparing = false;
            Hide();
            ShowActivated = true;
            Cloak(false);
        }

        /// <summary>A cloaked window is drawn as usual, but Windows doesn't put it on screen.</summary>
        private bool Cloak(bool on)
        {
            int value = on ? 1 : 0;
            return Native.DwmSetWindowAttribute(new WindowInteropHelper(this).EnsureHandle(), Native.DWMWA_CLOAK, ref value, 4) == 0;
        }

        public Task LearnTabs()
        {
            _windows = WindowSource.List();
            return RefreshChromeAsync(Native.GetForegroundWindow());
        }

        private async Task RefreshChromeAsync(IntPtr inFront)
        {
            try
            {
                _chromeTabs = await _reader.ListAsync(_windows, inFront);
                Rebuild(); // also when hidden: the next opening then has less to do
                await Task.Run(new Action(ChromeProfiles.Refresh));
            }
            catch (Exception e) { Log.Write("Chrome tabs: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8")); }
        }

        private async Task RefreshExplorerAsync()
        {
            try
            {
                _explorerTabs = await _explorer.ListAsync();
                Rebuild();
            }
            catch (Exception e) { Log.Write("Explorer tabs: " + e.GetType().Name + " 0x" + e.HResult.ToString("X8")); }
        }

        private Overview BuildOverview() =>
            CardBuilder.Build(Assembler.Build(_windows, _explorerTabs, _chromeTabs), Query.Text, _tree);

        private void Rebuild() => Rebuild(BuildOverview());

        private void Rebuild(Overview overview)
        {
            var keep = _userMoved ? _selected?.Identity : null;
            bool searching = !string.IsNullOrWhiteSpace(Query.Text);
            var wanted = _columnCount + "|" + _light + "|" + searching + "|" + overview.Fingerprint();
            bool changed = wanted != _shown;
            if (changed)
            {
                _shown = wanted;
                _columns = CardBuilder.Arrange(overview.Cards, _columnCount)
                    .Select(column => column.Select(card => new CardView(card, _light, searching)).ToList()).ToList();
                Columns.ItemsSource = _columns;
            }

            var rows = AllRows().ToList();
            var row = rows.FirstOrDefault(r => r.Identity == keep)
                ?? rows.FirstOrDefault(r => r.Tree.Item != null && r.Tree.Item.Id == overview.SuggestedId)
                ?? rows.FirstOrDefault();
            if (changed || row != _selected) Select(row); // selecting also scrolls, so not without reason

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
                    FitToCards();
                    break;
            }
        }

        private void ToggleCollapsed(string key)
        {
            if (!_tree.Collapsed.Remove(key)) _tree.Collapsed.Add(key);
            Rebuild();
            FitToCards();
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
                    case ItemKind.ChromeTab:
                        Native.BringForward(window);
                        await ConfirmAsync(_reader.ActivateAsync(item.Chrome!), "Chrome");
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

        private async Task CloseAsync(Item item)
        {
            if (item.Kind == ItemKind.Window)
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
        private void FitToMonitor(List<Card> cards)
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

            int wanted = Math.Min(4, Math.Max(2, cards.Count));
            _columnCount = Math.Max(1, Math.Min(wanted, (int)(maxWidth / ColumnWidth)));
            Resources["ColumnCount"] = _columnCount;
            Width = _columnCount * ColumnWidth + 16;
            Height = Math.Min(maxHeight, Math.Max(360, HeightFor(CardBuilder.Arrange(cards, _columnCount).Select(column => column.Select(card => card.Rows.Count)))));

            Native.GetWindowRect(handle, out var size);
            int top = work.Top + (work.Bottom - work.Top - (size.Bottom - size.Top)) / 2;
            Native.SetWindowPos(handle, IntPtr.Zero, work.Left + (work.Right - work.Left - (size.Right - size.Left)) / 2, top, 0, 0, flags);
            _screen = work;
            _scale = scale;
            _opened = new Placement { Top = top, Height = size.Bottom - size.Top };
        }

        /// <summary>Grows after expanding a card, and shrinks back after collapsing it.</summary>
        private void FitToCards()
        {
            var wanted = HeightFor(_columns.Select(column => column.Select(card => card.Rows.Count)));
            var place = _opened.Grow(wanted * _scale, _screen.Top, _screen.Bottom);
            var handle = new WindowInteropHelper(this).Handle;
            Native.GetWindowRect(handle, out var now);
            Native.SetWindowPos(handle, IntPtr.Zero, now.Left, (int)place.Top, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            Height = place.Height / _scale;
        }

        /// <summary>The height at which the longest column fits without scrolling.</summary>
        private static double HeightFor(IEnumerable<IEnumerable<int>> rowCounts) =>
            rowCounts.Max(column => column.Sum(rows => rows * RowHeight + 56)) + 110;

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
