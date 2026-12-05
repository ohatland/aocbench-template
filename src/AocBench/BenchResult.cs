using System.Text.Json;

namespace AocBench;

/// <summary>Result of benchmarking one solution against one input.</summary>
public sealed record BenchResult
{
    public const string Ok = "ok";
    public const string WrongAnswer = "wrong_answer";
    public const string Error = "error";

    /// <summary>"ok", "wrong_answer" or "error".</summary>
    public required string Status { get; init; }
    public string? Answer { get; init; }
    public string? Expected { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>First call in a fresh process, JIT included. Informational only.</summary>
    public double ColdNs { get; init; }

    public int WarmupCalls { get; init; }
    public double WarmupNs { get; init; }

    /// <summary>Number of Solve calls averaged into each measured run.</summary>
    public int CallsPerRun { get; init; }

    /// <summary>Time per call for each measured run, in nanoseconds.</summary>
    public double[] RunsNs { get; init; } = [];

    public double MinNs { get; init; }
    public double MedianNs { get; init; }
    public double MeanNs { get; init; }
    public double MaxNs { get; init; }
    public double StdDevNs { get; init; }

    public long AllocatedBytesPerCall { get; init; }

    public string? Runtime { get; init; }
    public string? Architecture { get; init; }

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static BenchResult FromJson(string json) =>
        JsonSerializer.Deserialize<BenchResult>(json, JsonOptions)
        ?? throw new JsonException("Empty benchmark result.");
}
