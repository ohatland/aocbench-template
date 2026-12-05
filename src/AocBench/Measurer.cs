using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AocBench;

public sealed record BenchOptions
{
    /// <summary>Number of measured runs that count.</summary>
    public int Runs { get; init; } = 10;

    /// <summary>Warmup continues until both this many calls and <see cref="WarmupMs"/> have passed.</summary>
    public int WarmupCalls { get; init; } = 50;
    public double WarmupMs { get; init; } = 1000;

    /// <summary>Warmup stops here regardless, so slow solutions do not warm up forever.</summary>
    public double MaxWarmupMs { get; init; } = 10_000;

    /// <summary>Fast solutions are called repeatedly until one measured run lasts about this long.</summary>
    public double TargetRunMs { get; init; } = 50;
}

/// <summary>
/// Measures a solver inside the current process:
/// one cold call, a warmup so the JIT reaches fully optimized code, then the measured runs.
/// </summary>
public static class Measurer
{
    private const int MaxCallsPerRun = 10_000_000;

    public static BenchResult Run(Func<ISolver> factory, string input, string? expected, BenchOptions options)
    {
        // Anything the solution prints is discarded, so debug output neither costs time nor pollutes results.
        var stdout = Console.Out;
        Console.SetOut(TextWriter.Null);
        try
        {
            return RunCore(factory, input, expected?.Trim(), options);
        }
        catch (Exception e)
        {
            return new BenchResult { Status = BenchResult.Error, ErrorMessage = e.ToString() };
        }
        finally
        {
            Console.SetOut(stdout);
        }
    }

    private static BenchResult RunCore(Func<ISolver> factory, string input, string? expected, BenchOptions o)
    {
        // 1. Cold call: includes JIT of the solution. Reported, never counted.
        long t = Stopwatch.GetTimestamp();
        string? first = factory().Solve(input);
        double coldNs = ElapsedNs(t);

        string answer = (first ?? "").Trim();
        if (expected is not null && answer != expected)
        {
            return new BenchResult
            {
                Status = BenchResult.WrongAnswer,
                Answer = answer,
                Expected = expected,
                ColdNs = coldNs,
            };
        }

        // 2. Warmup: enough calls and enough wall time for tiered compilation to finish.
        // It goes through TimeCalls, the exact call path the measurement uses. Warming up from
        // another loop lets the JIT inline Solve there and leaves the real method unoptimized,
        // which showed up as measured runs four times slower than the rest.
        // The chunk grows until one chunk takes about 10 ms, which also tells us the time per call.
        int warmupCalls = 0;
        int chunk = 1;
        double perCallNs;
        long warmupStart = Stopwatch.GetTimestamp();
        double warmupNs;
        do
        {
            double ns = TimeCalls(factory, input, chunk, out string? result);
            warmupCalls += chunk;
            if (!Same(result, answer)) return Inconsistent(result, answer, coldNs);

            perCallNs = ns / chunk;
            if (ns < 10e6 && chunk <= MaxCallsPerRun / 2) chunk *= 2;
            warmupNs = ElapsedNs(warmupStart);
        }
        while (warmupNs < o.MaxWarmupMs * 1e6
               && (warmupCalls < o.WarmupCalls || warmupNs < o.WarmupMs * 1e6));

        // 3. Fast solutions are called many times per run, so each run is long enough to time reliably.
        int callsPerRun = (int)Math.Clamp(Math.Ceiling(o.TargetRunMs * 1e6 / perCallNs), 1, MaxCallsPerRun);

        // 4. Measured runs.
        var runsNs = new double[o.Runs];
        long allocated = 0;
        for (int r = 0; r < o.Runs; r++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
            double ns = TimeCalls(factory, input, callsPerRun, out string? last);
            allocated += GC.GetTotalAllocatedBytes(precise: true) - allocBefore;

            if (!Same(last, answer)) return Inconsistent(last, answer, coldNs);
            runsNs[r] = ns / callsPerRun;
        }

        var sorted = (double[])runsNs.Clone();
        Array.Sort(sorted);
        double mean = sorted.Average();
        double variance = sorted.Length > 1
            ? sorted.Sum(x => (x - mean) * (x - mean)) / (sorted.Length - 1)
            : 0;

        return new BenchResult
        {
            Status = BenchResult.Ok,
            Answer = answer,
            Expected = expected,
            ColdNs = coldNs,
            WarmupCalls = warmupCalls,
            WarmupNs = warmupNs,
            CallsPerRun = callsPerRun,
            RunsNs = runsNs,
            MinNs = sorted[0],
            MedianNs = Median(sorted),
            MeanNs = mean,
            MaxNs = sorted[^1],
            StdDevNs = Math.Sqrt(variance),
            AllocatedBytesPerCall = allocated / ((long)o.Runs * callsPerRun),
            Runtime = RuntimeInformation.FrameworkDescription,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        };
    }

    // Fully optimized from the first call, so the loop itself adds as little as possible.
    // A new solver instance per call: constructor work counts, and no state carries over.
    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
    private static double TimeCalls(Func<ISolver> factory, string input, int calls, out string? last)
    {
        string? result = null;
        long t = Stopwatch.GetTimestamp();
        for (int i = 0; i < calls; i++)
        {
            result = factory().Solve(input);
        }
        double ns = ElapsedNs(t);
        last = result;
        return ns;
    }

    private static double ElapsedNs(long startTimestamp) =>
        (Stopwatch.GetTimestamp() - startTimestamp) * 1e9 / Stopwatch.Frequency;

    private static bool Same(string? result, string answer) =>
        result.AsSpan().Trim().SequenceEqual(answer);

    private static BenchResult Inconsistent(string? result, string answer, double coldNs) => new()
    {
        Status = BenchResult.Error,
        Answer = (result ?? "").Trim(),
        Expected = answer,
        ColdNs = coldNs,
        ErrorMessage = "The solution returned a different answer on a later call than on the first call. "
                       + "It probably keeps state between calls (static fields?).",
    };

    private static double Median(double[] sorted)
    {
        int mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
