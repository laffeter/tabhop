using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Everytab.Core;

namespace Everytab
{
    /// <summary>
    /// Runs when Chrome starts this exe for a profile. Passes messages between Chrome
    /// (stdin/stdout) and the app (named pipe), and exits when Chrome closes stdin.
    /// </summary>
    internal static class Bridge
    {
        private static volatile Stream? _app;

        public static void Run()
        {
            Log.Write("Connector: started by Chrome");
            var fromChrome = Console.OpenStandardInput();
            var toChrome = Console.OpenStandardOutput();
            Task.Run(() => KeepConnected(toChrome));
            try
            {
                while (Frames.ReadAsync(fromChrome).GetAwaiter().GetResult() is byte[] body)
                {
                    var app = _app;
                    if (app == null) continue; // not running; it asks for a fresh list when it starts
                    try { Frames.WriteAsync(app, body).GetAwaiter().GetResult(); }
                    catch (Exception e) when (e is IOException || e is ObjectDisposedException) { }
                }
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException) { }
        }

        private static async Task KeepConnected(Stream toChrome)
        {
            while (true)
            {
                using (var pipe = new NamedPipeClientStream(".", ChromeHub.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
                {
                    try
                    {
                        await Task.Run(() => pipe.Connect(500)).ConfigureAwait(false);
                        _app = pipe;
                        Log.Write("Connector: reached the app");
                        while (await Frames.ReadAsync(pipe).ConfigureAwait(false) is byte[] body)
                            await Frames.WriteAsync(toChrome, body).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is IOException || e is InvalidDataException || e is TimeoutException || e is UnauthorizedAccessException) { }
                    finally
                    {
                        if (_app != null)
                        {
                            _app = null;
                            try { await Frames.WriteAsync(toChrome, Json.Write(new ToChrome { Type = "app" })).ConfigureAwait(false); }
                            catch (IOException) { }
                        }
                    }
                }
                Thread.Sleep(1500);
            }
        }
    }
}
