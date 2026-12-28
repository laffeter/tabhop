using System;
using System.Windows.Threading;

namespace Everytab
{
    /// <summary>
    /// Keeps the remembered tabs of Chrome windows up to date, so they are known when a window
    /// gets minimized. Windows tells us when another window comes to the front. While Chrome is
    /// in front, its title is checked every second; its tabs are only read if that changed.
    /// </summary>
    internal sealed class ChromeWatcher : IDisposable
    {
        private readonly ChromeTabReader _reader;
        private readonly DispatcherTimer _timer;
        private readonly Native.WinEventProc _callback; // a field, so it is not garbage collected while Windows uses it
        private readonly IntPtr _hook;
        private IntPtr _current;
        private string _title = "";

        /// <summary>Must be created on a thread with a message loop, such as the UI thread.</summary>
        public ChromeWatcher(ChromeTabReader reader)
        {
            _reader = reader;
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (s, e) => CheckTitle();
            _callback = (hook, type, window, objectId, childId, thread, time) => OnForeground(window);
            // Includes changes we cause ourselves: jumping to a Chrome tab from the pop-up is a visit too.
            _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
                _callback, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
            if (_hook == IntPtr.Zero) Log.Write("Could not watch for window changes");
            OnForeground(Native.GetForegroundWindow());
        }

        private void OnForeground(IntPtr window)
        {
            if (window == _current) return;
            Native.GetWindowThreadProcessId(window, out uint process);
            if (process == WindowSource.OwnProcess) return; // our pop-up is only a stop on the way
            if (_current != IntPtr.Zero) _reader.Remember(_current); // last look before leaving
            _title = "";
            _current = WindowSource.IsChromeBrowser(window) ? window : IntPtr.Zero;
            if (_current != IntPtr.Zero) _timer.Start(); else _timer.Stop();
        }

        private void CheckTitle()
        {
            var title = Native.Title(_current);
            if (title == _title) return;
            _title = title;
            _reader.Remember(_current);
        }

        public void Dispose()
        {
            _timer.Stop();
            Native.UnhookWinEvent(_hook);
        }
    }
}
