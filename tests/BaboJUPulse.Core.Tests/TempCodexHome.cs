namespace BaboJUPulse.Core.Tests;

internal sealed class TempCodexHome : IDisposable
{
    internal TempCodexHome(string mode)
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "BaboJUPulseCodexTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
        File.WriteAllText(System.IO.Path.Combine(Path, "mode.txt"), mode);
    }

    internal string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
