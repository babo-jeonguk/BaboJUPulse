namespace TemperatureMetricsProbe;

internal static class Output
{
    public static void Line(string message) => Console.WriteLine(message);

    public static void Error(string message) => Console.Error.WriteLine(message);
}
