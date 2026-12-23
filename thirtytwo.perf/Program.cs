namespace thirtytwo.perf;

/// <summary>
///  Runs the selected benchmarks, or the paced graph refresh scenarios when the first argument is <c>graph</c>.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["graph", .. string[] options])
        {
            GraphRefreshScenarios.Run(options);
            return;
        }

        BenchmarkDotNet.Running.BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }
}
