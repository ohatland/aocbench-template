namespace AocBench;

/// <summary>
/// The contract every solution implements. A solution contains exactly one
/// public class with a public parameterless constructor that implements this.
/// </summary>
public interface ISolver
{
    /// <summary>
    /// Solves one puzzle part.
    /// </summary>
    /// <param name="input">
    /// The full puzzle input exactly as downloaded, including the trailing
    /// newline. Line endings are always "\n".
    /// </param>
    /// <returns>The answer, as it would be typed into the answer box.</returns>
    string Solve(string input);
}
