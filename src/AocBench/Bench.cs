using System.Globalization;
using System.Reflection;

namespace AocBench;

/// <summary>Command line entry point shared by every solution.</summary>
public static class Bench
{
    public const int ExitOk = 0;
    public const int ExitWrongAnswer = 2;
    public const int ExitError = 3;
    public const int ExitUsage = 64;

    private const string Usage = """
        Usage:
          solve [input-file]         Print the answer. Reads stdin when no file is given.
          bench <input-file> [options]
              --expected <file>      File with the expected answer.
              --runs <n>             Measured runs (default 10).
              --json <file>          Also write the full result as JSON.
          serve <input-file>         Used by the runner: it sends the calls and keeps the clock itself.
        """;

    public static int Run(Assembly solutionAssembly, string[] args)
    {
        try
        {
            var factory = FindSolver(solutionAssembly);
            if (args.Length == 0 || args[0] == "solve") return Solve(factory, args.Skip(1).ToArray());
            if (args[0] == "bench") return RunBench(factory, args[1..]);
            if (args[0] == "serve")
            {
                if (args.Length != 2) throw new UsageException("serve needs exactly one input file.");
                return Server.Serve(factory, ReadInput(args[1]));
            }
            throw new UsageException($"Unknown command '{args[0]}'.");
        }
        catch (UsageException e)
        {
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine(Usage);
            return ExitUsage;
        }
    }

    private static int Solve(Func<ISolver> factory, string[] args)
    {
        string input = args.Length > 0 ? ReadInput(args[0]) : NormalizeInput(Console.In.ReadToEnd());
        Console.WriteLine(factory().Solve(input));
        return ExitOk;
    }

    private static int RunBench(Func<ISolver> factory, string[] args)
    {
        string? inputFile = null, expectedFile = null, jsonFile = null;
        var options = new BenchOptions();

        for (int i = 0; i < args.Length; i++)
        {
            string Value() => i + 1 < args.Length
                ? args[++i]
                : throw new UsageException($"Missing value for {args[i]}.");

            switch (args[i])
            {
                case "--expected": expectedFile = Value(); break;
                case "--json": jsonFile = Value(); break;
                case "--runs":
                    if (!int.TryParse(Value(), out int runs) || runs < 1)
                        throw new UsageException("--runs must be a positive integer.");
                    options = options with { Runs = runs };
                    break;
                default:
                    if (args[i].StartsWith('-')) throw new UsageException($"Unknown option '{args[i]}'.");
                    if (inputFile is not null) throw new UsageException("Only one input file can be given.");
                    inputFile = args[i];
                    break;
            }
        }

        if (inputFile is null) throw new UsageException("bench needs an input file.");

        string input = ReadInput(inputFile);
        string? expected = expectedFile is null ? null : File.ReadAllText(expectedFile);

        var result = Measurer.Run(factory, input, expected, options);

        if (jsonFile is not null) File.WriteAllText(jsonFile, result.ToJson());
        Console.WriteLine(Describe(result));

        return result.Status switch
        {
            BenchResult.Ok => ExitOk,
            BenchResult.WrongAnswer => ExitWrongAnswer,
            _ => ExitError,
        };
    }

    private static string Describe(BenchResult r) => r.Status switch
    {
        BenchResult.Ok => $"""
            Answer:     {r.Answer}{(r.Expected is null ? "  (not checked, no --expected given)" : "  (correct)")}
            Cold start: {FormatTime(r.ColdNs)}  (first call, JIT included, does not count)
            Median:     {FormatTime(r.MedianNs)}  <- counts
            Min / max:  {FormatTime(r.MinNs)} / {FormatTime(r.MaxNs)}
            Std dev:    {FormatTime(r.StdDevNs)}  ({(r.MeanNs > 0 ? r.StdDevNs / r.MeanNs * 100 : 0).ToString("0.0", CultureInfo.InvariantCulture)} %)
            Allocated:  {FormatBytes(r.AllocatedBytesPerCall)} per call
            Runs:       {r.RunsNs.Length} x {r.CallsPerRun} call(s), after {r.WarmupCalls} warmup calls
            """,
        BenchResult.WrongAnswer => $"WRONG ANSWER: got '{r.Answer}', expected '{r.Expected}'.",
        _ => $"ERROR: {r.ErrorMessage}",
    };

    public static string FormatTime(double ns)
    {
        var c = CultureInfo.InvariantCulture;
        return ns switch
        {
            < 1e3 => ns.ToString("0.0", c) + " ns",
            < 1e6 => (ns / 1e3).ToString("0.00", c) + " µs",
            < 1e9 => (ns / 1e6).ToString("0.00", c) + " ms",
            _ => (ns / 1e9).ToString("0.000", c) + " s",
        };
    }

    public static string FormatBytes(long bytes)
    {
        var c = CultureInfo.InvariantCulture;
        return bytes switch
        {
            < 1024 => bytes.ToString(c) + " B",
            < 1024 * 1024 => (bytes / 1024.0).ToString("0.0", c) + " KB",
            _ => (bytes / (1024.0 * 1024.0)).ToString("0.0", c) + " MB",
        };
    }

    private static string ReadInput(string path)
    {
        if (!File.Exists(path)) throw new UsageException($"Input file not found: {path}");
        return NormalizeInput(File.ReadAllText(path));
    }

    /// <summary>
    /// The form every solution gets its input in, here and on the portal: "\n" line endings and no newline
    /// or blank lines at the end, so splitting on "\n" gives no empty last line. Spaces at the end of the
    /// last line with something on it are kept: they can be part of a grid.
    /// </summary>
    public static string NormalizeInput(string input)
    {
        input = input.Replace("\r\n", "\n");
        int end = input.Length;
        while (true)
        {
            int lineStart = end == 0 ? 0 : input.LastIndexOf('\n', end - 1) + 1;
            if (!input.AsSpan(lineStart, end - lineStart).IsWhiteSpace()) break;
            if (lineStart == 0) return "";
            end = lineStart - 1; // drop the blank line and the newline before it
        }
        return input[..end];
    }

    private static Func<ISolver> FindSolver(Assembly assembly)
    {
        var candidates = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ISolver).IsAssignableFrom(t))
            .ToList();

        if (candidates.Any(t => t.IsGenericTypeDefinition))
            throw new UsageException(
                "The class implementing AocBench.ISolver cannot be generic: "
                + string.Join(", ", candidates.Where(t => t.IsGenericTypeDefinition).Select(t => t.FullName)));

        if (candidates.Count == 0)
            throw new UsageException("No class implementing AocBench.ISolver was found in the solution.");
        if (candidates.Count > 1)
            throw new UsageException(
                "Exactly one class may implement AocBench.ISolver, found: "
                + string.Join(", ", candidates.Select(t => t.FullName)));

        var type = candidates[0];
        if (type.GetConstructor(Type.EmptyTypes) is null)
            throw new UsageException($"{type.FullName} needs a public parameterless constructor.");

        return typeof(Bench)
            .GetMethod(nameof(Create), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type)
            .CreateDelegate<Func<ISolver>>();
    }

    private static ISolver Create<T>() where T : ISolver, new() => new T();

    private sealed class UsageException(string message) : Exception(message);
}
