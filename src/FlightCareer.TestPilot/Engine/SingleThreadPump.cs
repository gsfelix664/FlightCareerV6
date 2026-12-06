using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Executa uma tarefa assíncrona em uma única thread com <see cref="SynchronizationContext"/> próprio,
    /// replicando a serialização da thread de UI para continuações fire-and-forget do <c>FlightMonitor</c>.
    /// </summary>
    public static class SingleThreadPump
    {
        public static void Run(Func<Task> main)
        {
            ArgumentNullException.ThrowIfNull(main);

            var prevContext = SynchronizationContext.Current;
            using var ctx = new SingleThreadSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(ctx);
            try
            {
                var task = main();
                task.ContinueWith(_ => ctx.Complete(), TaskScheduler.Default);
                ctx.RunOnCurrentThread();
                task.GetAwaiter().GetResult();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(prevContext);
            }
        }

        public static T Run<T>(Func<Task<T>> main)
        {
            ArgumentNullException.ThrowIfNull(main);
            T result = default!;
            Run(async () => { result = await main(); });
            return result;
        }

        private sealed class SingleThreadSynchronizationContext : SynchronizationContext, IDisposable
        {
            private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
            private readonly int _threadId = Environment.CurrentManagedThreadId;

            public override void Post(SendOrPostCallback d, object? state)
            {
                try
                {
                    _queue.Add((d, state));
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                {
                    Debug.WriteLine($"[SingleThreadPump] Post ignorado após encerramento da fila: {ex.Message}");
                }
            }

            public override void Send(SendOrPostCallback d, object? state)
            {
                if (Environment.CurrentManagedThreadId == _threadId)
                {
                    d(state);
                    return;
                }

                using var done = new ManualResetEventSlim(false);
                ExceptionDispatchInfo? edi = null;
                Post(_ =>
                {
                    try
                    {
                        d(state);
                    }
                    catch (Exception ex)
                    {
                        edi = ExceptionDispatchInfo.Capture(ex);
                    }
                    finally
                    {
                        done.Set();
                    }
                }, null);

                done.Wait();
                edi?.Throw();
            }

            public override SynchronizationContext CreateCopy() => this;

            public void Complete()
            {
                try
                {
                    _queue.CompleteAdding();
                }
                catch (ObjectDisposedException ex)
                {
                    Debug.WriteLine($"[SingleThreadPump] Fila já descartada: {ex.Message}");
                }
            }

            public void RunOnCurrentThread()
            {
                foreach (var (cb, state) in _queue.GetConsumingEnumerable())
                {
                    cb(state);
                }
            }

            public void Dispose() => _queue.Dispose();
        }
    }
}
