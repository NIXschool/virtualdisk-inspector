using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Security;

/// <summary>A file system parser did not return in time (damaged or crafted metadata).</summary>
public sealed class FileSystemHangException()
    : IOException(Loc.T("sec.fsHang"));

/// <summary>
/// Runs file system calls of third-party parsers on a worker thread with a time limit. Crafted metadata can drive a
/// parser into an endless loop (e.g. an ext directory record of length 0 in DiscUtils); without this the whole program
/// would freeze. On a timeout the caller gets <see cref="FileSystemHangException"/>, the stuck worker is abandoned
/// (background thread, ends with the process) and a fresh worker takes over for further calls.
/// </summary>
internal sealed class Watchdog
{
    private Worker _worker = new();

    /// <summary>Time limit per call; <c>VDI_FS_TIMEOUT</c> (seconds) overrides it for tests.</summary>
    public static TimeSpan Timeout { get; } =
        int.TryParse(Environment.GetEnvironmentVariable("VDI_FS_TIMEOUT"), out var s) && s > 0 ? TimeSpan.FromSeconds(s) : TimeSpan.FromSeconds(60);

    public T Run<T>(Func<T> action)
    {
        var worker = _worker;
        if (worker.IsCurrentThread)
        {
            return action(); // nested call from inside a guarded call
        }

        var job = new Job<T>(action);
        worker.Post(job);
        if (!job.Done.Wait(Timeout))
        {
            _worker = new Worker(); // the old thread is stuck in the parser: give up on it
            throw new FileSystemHangException();
        }

        if (job.Error != null)
        {
            ExceptionDispatchInfo.Throw(job.Error);
        }

        return job.Result!;
    }

    public void Run(Action action) => Run<object?>(() =>
    {
        action();
        return null;
    });

    private interface IJob
    {
        void Execute();
    }

    private sealed class Job<T>(Func<T> action) : IJob
    {
        public ManualResetEventSlim Done { get; } = new();

        public T? Result { get; private set; }

        public Exception? Error { get; private set; }

        public void Execute()
        {
            try
            {
                Result = action();
            }
            catch (Exception ex)
            {
                Error = ex;
            }
            finally
            {
                Done.Set();
            }
        }
    }

    private sealed class Worker
    {
        private readonly BlockingCollection<IJob> _queue = [];
        private readonly Thread _thread;

        public Worker()
        {
            // generous stack: parsers recurse through deep directory trees
            _thread = new Thread(Loop, 16 << 20) { IsBackground = true, Name = "VDI file system worker" };
            _thread.Start();
        }

        public bool IsCurrentThread => Thread.CurrentThread == _thread;

        public void Post(IJob job) => _queue.Add(job);

        private void Loop()
        {
            foreach (var job in _queue.GetConsumingEnumerable())
            {
                job.Execute();
            }
        }
    }
}
