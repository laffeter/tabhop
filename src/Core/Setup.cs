namespace Tabhop.Core
{
    public enum StartAs { Run, OfferInstall, OfferUpdate, StartInstalled }

    /// <summary>Decides what starting the app should do, depending on which copy was started.</summary>
    public static class Setup
    {
        /// <param name="isInstalledCopy">The started file is the installed one.</param>
        /// <param name="installed">Contents of the installed file, or null when there is none.</param>
        /// <param name="mayAsk">False once someone chose to run without installing.</param>
        public static StartAs Decide(bool isInstalledCopy, byte[]? installed, byte[] started, bool mayAsk)
        {
            if (isInstalledCopy) return StartAs.Run;
            if (installed == null) return mayAsk ? StartAs.OfferInstall : StartAs.Run;
            // Compares contents, not versions: test builds often share a version number.
            return Same(installed, started) ? StartAs.StartInstalled : StartAs.OfferUpdate;
        }

        /// <summary>"0.1.0+451e967c..." becomes "0.1.0 (451e967)".</summary>
        public static string ShortVersion(string? version)
        {
            if (string.IsNullOrEmpty(version)) return "";
            int plus = version!.IndexOf('+');
            if (plus < 0) return version;
            var build = version.Substring(plus + 1);
            return version.Substring(0, plus) + " (" + (build.Length > 7 ? build.Substring(0, 7) : build) + ")";
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
