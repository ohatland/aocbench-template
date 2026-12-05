using System.Runtime.InteropServices;

namespace AocBench;

/// <summary>
/// Linux only: keeps the first of the process's CPUs free for the thread that calls Solve, by moving the
/// runtime's own threads (the JIT's background compiler and the like) to the rest.
/// </summary>
/// <remarks>
/// The calling thread sleeps between requests, and when background compilation had taken its core meanwhile,
/// the next request could start milliseconds late. Measured on the Pi with isolcpus (whose cores are not load
/// balanced) and a 10 ms solution: 15 of 40 runs were 1-14 ms late without this. The Pi now keeps its measuring
/// cores with a load-balanced cpuset; this still keeps the calling thread's core free.
/// The calling thread itself keeps the full mask, after one hop to the first CPU so that is where it
/// wakes up: threads the solution starts from it inherit the full mask and can use every core. Thread-pool
/// workers, which run the solution's tasks, and threads the solution started are never moved: they would
/// lose the first core for good, and a solution that waits for its tasks would get one core less. The
/// process keeps its full mask too, so .NET still sees all of them.
/// </remarks>
internal static class ThreadPinning
{
    private static int _mainTid;
    private static ulong _othersMask;

    /// <summary>Does nothing off Linux, with fewer than two CPUs, or when /proc cannot be read.</summary>
    public static void PinCurrentThread()
    {
        if (!OperatingSystem.IsLinux()) return;
        try
        {
            if (sched_getaffinity(0, sizeof(ulong), out ulong mask) != 0) return;
            if (ulong.PopCount(mask) < 2) return;

            ulong first = mask & (~mask + 1); // lowest CPU
            int tid = gettid();
            // Moving there and back again leaves the thread on the first CPU, where it then keeps waking up.
            if (sched_setaffinity(tid, sizeof(ulong), ref first) != 0) return;
            Thread.Yield();
            sched_setaffinity(tid, sizeof(ulong), ref mask);

            _othersMask = mask & ~first;
            _mainTid = tid;
            MoveOtherThreads();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            _mainTid = 0;
        }
    }

    /// <summary>Moves the runtime's threads started since the last call off the first CPU.</summary>
    public static void MoveOtherThreads()
    {
        if (_mainTid == 0) return;
        try
        {
            foreach (string task in Directory.EnumerateDirectories("/proc/self/task"))
            {
                if (int.TryParse(Path.GetFileName(task), out int tid) && tid != _mainTid && IsRuntimeThread(task))
                {
                    ulong others = _othersMask;
                    sched_setaffinity(tid, sizeof(ulong), ref others); // a thread that just ended fails, fine
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _mainTid = 0; // /proc is not readable here: measure unpinned rather than fail
        }
    }

    /// <summary>
    /// The runtime names its own threads ".NET ..." (Linux keeps 15 characters: ".NET Tiered Com", ".NET Finalizer").
    /// Thread-pool workers are named too, but they run the solution's work. Unnamed threads the solution
    /// started have the process name.
    /// </summary>
    private static bool IsRuntimeThread(string task)
    {
        string name;
        try { name = File.ReadAllText(Path.Combine(task, "comm")).TrimEnd('\n'); }
        catch (IOException) { return false; } // the thread just ended
        return name.StartsWith(".NET ", StringComparison.Ordinal)
            && !name.StartsWith(".NET TP Worker", StringComparison.Ordinal)
            && !name.StartsWith(".NET Long Runni", StringComparison.Ordinal);
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int sched_getaffinity(int pid, nint size, out ulong mask);

    [DllImport("libc", SetLastError = true)]
    private static extern int sched_setaffinity(int pid, nint size, ref ulong mask);

    [DllImport("libc")]
    private static extern int gettid();
}
