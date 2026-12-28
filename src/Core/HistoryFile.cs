using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Everytab.Core
{
    /// <summary>Reads a copy of Chrome's history with the SQLite library that is part of Windows 10 and 11.</summary>
    public static class HistoryFile
    {
        private const string Library = "winsqlite3";
        private const int Ok = 0, Row = 100, Done = 101, ReadWrite = 2;

        /// <summary>Title and address of every visited page, latest visit first. Read lazily.</summary>
        public static IEnumerable<KeyValuePair<string, string>> Pages(string path)
        {
            IntPtr db = IntPtr.Zero, query = IntPtr.Zero;
            try
            {
                // Writable, because a copy made while Chrome was saving may need to undo a half-finished write.
                Check(sqlite3_open_v2(Utf8(path), out db, ReadWrite, IntPtr.Zero));
                Check(sqlite3_prepare_v2(db, Utf8("SELECT title, url FROM urls WHERE title <> '' ORDER BY last_visit_time DESC"),
                    -1, out query, IntPtr.Zero));
                int result;
                while ((result = sqlite3_step(query)) == Row)
                    yield return new KeyValuePair<string, string>(Text(query, 0), Text(query, 1));
                if (result != Done) Check(result);
            }
            finally
            {
                if (query != IntPtr.Zero) sqlite3_finalize(query);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }

        private static void Check(int result)
        {
            if (result != Ok) throw new IOException("SQLite error " + result);
        }

        private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

        private static string Text(IntPtr query, int column)
        {
            var start = sqlite3_column_text(query, column);
            if (start == IntPtr.Zero) return "";
            var bytes = new byte[sqlite3_column_bytes(query, column)];
            Marshal.Copy(start, bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }

        [DllImport(Library)] private static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Library)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr query, IntPtr tail);
        [DllImport(Library)] private static extern int sqlite3_step(IntPtr query);
        [DllImport(Library)] private static extern IntPtr sqlite3_column_text(IntPtr query, int column);
        [DllImport(Library)] private static extern int sqlite3_column_bytes(IntPtr query, int column);
        [DllImport(Library)] private static extern int sqlite3_finalize(IntPtr query);
        [DllImport(Library)] private static extern int sqlite3_close(IntPtr db);
    }
}
