using System.IO;
using BaboJUPulse.Core.Providers.Antigravity;

namespace BaboJUPulse.Antigravity.StatusLine;

/// <summary>
/// Silent Antigravity status-line forwarding helper. It reads bounded JSON from stdin,
/// writes only the allowlisted quota fields through the shared local capture contract,
/// and writes nothing to stdout so the user's existing status line keeps its output.
/// </summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            using var input = Console.OpenStandardInput();
            await AntigravityStatusLineForwarder.RunAsync(
                input,
                args,
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (ArgumentException)
        {
        }
        catch (OperationCanceledException)
        {
        }

        return 0;
    }
}
