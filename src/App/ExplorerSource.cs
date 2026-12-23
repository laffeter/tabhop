using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using Everytab.Core;

namespace Everytab
{
    /// <summary>
    /// File Explorer tabs. Everything runs on one background thread, because Explorer can be
    /// slow to answer (for example on a disconnected network drive) and must not freeze the UI.
    /// </summary>
    internal sealed class ExplorerSource
    {
        private readonly BlockingCollection<Action> _work = new BlockingCollection<Action>();

        public ExplorerSource()
        {
            var thread = new Thread(() => { foreach (var job in _work.GetConsumingEnumerable()) job(); })
            { IsBackground = true, Name = "Explorer" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public Task<List<ExplorerTab>> ListAsync() => Run(List);

        /// <summary>True only when the requested tab is confirmed to be the visible one.</summary>
        public Task<bool> ActivateAsync(ExplorerTab tab) => Run(() => Activate(tab));

        private Task<T> Run<T>(Func<T> job)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _work.Add(() =>
            {
                try { done.SetResult(job()); }
                catch (Exception e) { done.SetException(e); }
            });
            return done.Task;
        }

        private static List<ExplorerTab> List()
        {
            var result = new List<ExplorerTab>();
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
            dynamic windows = shell.Windows(); // one entry per tab
            int count = windows.Count;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    dynamic? entry = windows.Item(i);
                    if (entry == null) continue;
                    long handle = Convert.ToInt64(entry.HWND);
                    if (Native.ClassName(new IntPtr(handle)) != "CabinetWClass") continue;
                    string url = entry.LocationURL ?? "";
                    result.Add(new ExplorerTab
                    {
                        WindowHandle = handle,
                        TabHandle = TabHandle((object)entry),
                        Name = entry.LocationName ?? "",
                        Location = Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.IsFile ? uri.LocalPath : url,
                    });
                }
                catch (Exception e) when (e is COMException || e is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
                {
                    // This tab closed while we were reading the list.
                }
            }
            return result;
        }

        private static long TabHandle(object entry)
        {
            try
            {
                var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); // SID_STopLevelBrowser
                var iid = typeof(IOleWindow).GUID;
                ((IServiceProvider)entry).QueryService(ref service, ref iid, out object browser);
                ((IOleWindow)browser).GetWindow(out IntPtr h);
                return h.ToInt64();
            }
            catch (Exception e) when (e is COMException || e is InvalidCastException) { return 0; }
        }

        private static bool Activate(ExplorerTab tab)
        {
            var window = new IntPtr(tab.WindowHandle);
            if (!Native.BringForward(window) && !Native.IsWindow(window)) return false;
            if (tab.TabHandle == 0) return false;
            if (IsCurrent(tab)) return true;

            // Explorer has no "select tab" call, so use the tab strip's accessibility interface.
            // Names can repeat, so try each match and check which tab really became visible.
            var strip = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            var candidates = strip.Cast<AutomationElement>()
                .Select(e => new { Element = e, e.Current.Name })
                .Where(c => c.Name.IndexOf(tab.Name, StringComparison.CurrentCultureIgnoreCase) >= 0)
                .OrderBy(c => c.Name.Length);
            foreach (var candidate in candidates)
            {
                if (!candidate.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern)) continue;
                ((SelectionItemPattern)pattern).Select();
                for (int i = 0; i < 15; i++)
                {
                    if (IsCurrent(tab)) return true;
                    Thread.Sleep(20);
                }
            }
            return false;
        }

        /// <summary>The visible tab is the topmost of the window's tab children.</summary>
        private static bool IsCurrent(ExplorerTab tab) =>
            Native.FindWindowEx(new IntPtr(tab.WindowHandle), IntPtr.Zero, "ShellTabWindowClass", null).ToInt64() == tab.TabHandle;

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider
        {
            void QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IOleWindow
        {
            void GetWindow(out IntPtr hwnd);
        }
    }
}
