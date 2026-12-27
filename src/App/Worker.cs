using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Everytab
{
    /// <summary>
    /// Runs jobs one at a time on its own thread. Other programs can be slow to answer our
    /// questions, and that must never freeze the pop-up.
    /// </summary>
    internal sealed class Worker
    {
        private readonly BlockingCollection<Action> _jobs = new BlockingCollection<Action>();

        public Worker(string name)
        {
            var thread = new Thread(() => { foreach (var job in _jobs.GetConsumingEnumerable()) job(); })
            { IsBackground = true, Name = name };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public Task<T> Run<T>(Func<T> job)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _jobs.Add(() =>
            {
                try { done.SetResult(job()); }
                catch (Exception e) { done.SetException(e); }
            });
            return done.Task;
        }
    }
}
