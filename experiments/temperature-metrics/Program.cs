namespace TemperatureMetricsProbe;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (!OperatingSystem.IsWindows())
        {
            Output.Error("This probe runs on Windows only.");
            return 1;
        }

        if (!ProbeOptions.TryParse(args, out ProbeOptions? options, out string? parseError)
            || options is null)
        {
            Output.Error(parseError ?? "invalid arguments");
            Output.Error(ProbeOptions.Usage);
            return 2;
        }

        if (options.ShowHelp)
        {
            Output.Line(ProbeOptions.Usage);
            return 0;
        }

        if (options.SelfTest)
        {
            return SelfTest.Run();
        }

        return await ProbeRunner.RunAsync(options).ConfigureAwait(false);
    }
}
