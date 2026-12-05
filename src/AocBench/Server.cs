using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace AocBench;

/// <summary>
/// The measured process when the runner keeps the clock (the "serve" command). The submitted code runs
/// in this process, so nothing here is trusted with timing or with the answer: this only calls Solve
/// when told to, and the runner, in another process, times each request and checks the answer.
/// </summary>
/// <remarks>
/// One line per message. The process says <c>ready</c> (with the runtime and architecture) once the input is
/// read, then answers:
/// <list type="bullet">
/// <item><c>call &lt;n&gt; &lt;id&gt;</c>: n calls, each on a new solver. Answer:
/// <c>done &lt;id&gt; &lt;bytes allocated&gt; &lt;answer of the last call as a JSON string&gt;</c>.</item>
/// <item><c>gc &lt;id&gt;</c>: a full collection, so garbage from earlier calls is not collected in a measured one.
/// Answer: <c>ok &lt;id&gt;</c>.</item>
/// <item><c>quit</c>: exit.</item>
/// </list>
/// When Solve throws, the answer is <c>error &lt;message as a JSON string&gt;</c> and the process exits.
/// The id is a random value the runner picks for each request, so a line the solution writes to standard output
/// blindly cannot pass for an answer. This is not a wall: the solution runs in this process and could read the
/// requests from stdin itself and answer them. To answer correctly without the work it still needs the answer
/// from an earlier call, the same cheat as keeping it in a static field, which nothing here can rule out. The byte count covers the calling thread only and is
/// informational.
/// </remarks>
public static class Server
{
    public static int Serve(Func<ISolver> factory, string input)
    {
        // The protocol gets its own handles on stdin and stdout. Anything the solution prints is discarded.
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        var commands = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        Console.SetOut(TextWriter.Null);
        Console.SetIn(TextReader.Null);

        // Before anything else starts threads that could end up on the measuring core.
        ThreadPinning.PinCurrentThread();
        output.WriteLine("ready " + JsonSerializer.Serialize(new[]
        {
            RuntimeInformation.FrameworkDescription, RuntimeInformation.ProcessArchitecture.ToString(),
        }));
        while (commands.ReadLine() is string line)
        {
            string[] parts = line.Split(' ');
            switch (parts[0])
            {
                case "call" when parts.Length == 3 && int.TryParse(parts[1], out int calls) && calls >= 0:
                    string? result;
                    long allocated;
                    try
                    {
                        // Inside the runner's timed window, so only the cheap per-thread counter: the precise
                        // process-wide one suspends the runtime. Allocations on threads the solution starts
                        // itself are not counted.
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        result = Calls(factory, input, calls);
                        allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    }
                    catch (Exception e)
                    {
                        output.WriteLine("error " + JsonSerializer.Serialize(e.ToString()));
                        Environment.Exit(Bench.ExitError);
                        return Bench.ExitError;
                    }
                    output.WriteLine($"done {parts[2]} {allocated} {JsonSerializer.Serialize(result ?? "")}");
                    break;
                case "gc" when parts.Length == 2:
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    ThreadPinning.MoveOtherThreads();
                    output.WriteLine("ok " + parts[1]);
                    break;
                case "quit":
                    // Exit, not return: returning waits for any foreground thread the solution left running.
                    Environment.Exit(Bench.ExitOk);
                    return Bench.ExitOk;
                default:
                    output.WriteLine("error " + JsonSerializer.Serialize($"Unknown command '{line}'."));
                    Environment.Exit(Bench.ExitUsage);
                    return Bench.ExitUsage;
            }
        }
        Environment.Exit(Bench.ExitOk);
        return Bench.ExitOk;
    }

    // Fully optimized from the first call, so the loop itself adds as little as possible.
    // A new solver instance per call: constructor work counts.
    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
    private static string? Calls(Func<ISolver> factory, string input, int calls)
    {
        string? result = null;
        for (int i = 0; i < calls; i++)
        {
            result = factory().Solve(input);
        }
        return result;
    }
}
