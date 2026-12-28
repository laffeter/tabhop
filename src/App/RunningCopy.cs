using System;
using System.Diagnostics;
using System.Threading;

namespace Tabhop
{
    /// <summary>Signals between copies of Tabhop: only one runs at a time.</summary>
    internal static class RunningCopy
    {
        public const string ShowSignal = @"Local\Tabhop-Show", ExitSignal = @"Local\Tabhop-Exit";

        private static bool Exists => Send(ShowSignal, false);

        /// <summary>Asks the running copy to exit. False if one is still running afterwards.</summary>
        public static bool Stop()
        {
            if (!Exists) return true;
            if (!Send(ExitSignal, true)) return false; // a build from before this signal existed
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 5000; Thread.Sleep(50))
                if (!Exists) return true;
            return false;
        }

        private static bool Send(string signal, bool set)
        {
            if (!EventWaitHandle.TryOpenExisting(signal, out var handle)) return false;
            using (handle) if (set) handle.Set();
            return true;
        }
    }
}
