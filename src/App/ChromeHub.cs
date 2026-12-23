using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Everytab.Core;

namespace Everytab
{
    /// <summary>
    /// Chrome starts one bridge process (this same exe) per profile. Each connects here over a
    /// named pipe that only the current Windows user can open.
    /// </summary>
    internal sealed class ChromeHub
    {
        public static string PipeName => "Everytab-" + WindowsIdentity.GetCurrent().User!.Value;

        private sealed class Connection
        {
            public Stream Stream = null!;
            public ChromeProfile? Profile;
            public readonly SemaphoreSlim Writing = new SemaphoreSlim(1);
        }

        private readonly ConcurrentDictionary<Connection, bool> _connections = new ConcurrentDictionary<Connection, bool>();
        private readonly ConcurrentDictionary<int, TaskCompletionSource<bool>> _waiting = new ConcurrentDictionary<int, TaskCompletionSource<bool>>();
        private int _nextRequest;

        /// <summary>Raised on a background thread.</summary>
        public event Action? Changed;

        public List<ChromeProfile> Profiles =>
            _connections.Keys.Select(c => c.Profile).Where(p => p != null).Select(p => p!)
                .GroupBy(p => p.Id).Select(g => g.First()).ToList();

        public void Start() => Task.Run(AcceptAsync);

        public Task<bool> ActivateAsync(string profileId, int tabId) => AskAsync("activate", profileId, tabId);
        public Task<bool> CloseAsync(string profileId, int tabId) => AskAsync("close", profileId, tabId);

        private async Task AcceptAsync()
        {
            while (true)
            {
                NamedPipeServerStream? pipe = null;
                try
                {
                    var security = new PipeSecurity();
                    security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!,
                        PipeAccessRights.FullControl, AccessControlType.Allow));
                    pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous, 65536, 65536, security);
                    await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                    _ = ServeAsync(pipe);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    pipe?.Dispose();
                    Log.Write("Chrome pipe: " + e.Message);
                    await Task.Delay(1000).ConfigureAwait(false);
                }
            }
        }

        private async Task ServeAsync(Stream pipe)
        {
            var connection = new Connection { Stream = pipe };
            _connections[connection] = true;
            try
            {
                await SendAsync(connection, new ToChrome { Type = "refresh" }).ConfigureAwait(false);
                while (await Frames.ReadAsync(pipe).ConfigureAwait(false) is byte[] body)
                    Handle(connection, Json.Read<FromChrome>(body));
            }
            catch (Exception e)
            {
                // A broken or malformed connection only affects its own profile.
                Log.Write("Chrome connection ended: " + e.GetType().Name);
            }
            finally
            {
                _connections.TryRemove(connection, out _);
                pipe.Dispose();
                Changed?.Invoke();
            }
        }

        private void Handle(Connection connection, FromChrome message)
        {
            if (message.Type == "snapshot" && message.ProfileId != null)
            {
                if (connection.Profile == null) Log.Write("Chrome profile connected, windows: " + (message.Windows?.Count ?? 0));
                connection.Profile = new ChromeProfile
                {
                    Id = message.ProfileId,
                    Label = message.Label ?? "",
                    Windows = message.Windows ?? new List<ChromeWindow>(),
                };
                Changed?.Invoke();
            }
            else if (message.Type == "done" && _waiting.TryRemove(message.RequestId, out var waiting))
            {
                waiting.TrySetResult(message.Ok);
            }
        }

        private async Task<bool> AskAsync(string type, string profileId, int tabId)
        {
            var connection = _connections.Keys.FirstOrDefault(c => c.Profile?.Id == profileId);
            if (connection == null) return false;
            int id = Interlocked.Increment(ref _nextRequest);
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting[id] = answer;
            try
            {
                await SendAsync(connection, new ToChrome { Type = type, RequestId = id, TabId = tabId }).ConfigureAwait(false);
                return await Task.WhenAny(answer.Task, Task.Delay(1500)).ConfigureAwait(false) == answer.Task && answer.Task.Result;
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException) { return false; }
            finally { _waiting.TryRemove(id, out _); }
        }

        private static async Task SendAsync(Connection connection, ToChrome message)
        {
            await connection.Writing.WaitAsync().ConfigureAwait(false);
            try { await Frames.WriteAsync(connection.Stream, Json.Write(message)).ConfigureAwait(false); }
            finally { connection.Writing.Release(); }
        }
    }
}
