// Fixed entry point, compiled into every solution by build/Solution.props.
// Do not add your own Program.cs or top-level statements to a solution.
return AocBench.Bench.Run(typeof(Program).Assembly, args);
