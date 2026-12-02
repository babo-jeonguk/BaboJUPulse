using System.IO;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.ClaudeCode.StatusLine;

/// <summary>
/// Silent status-line forwarding helper. It reads bounded JSON from stdin, persists only
/// the allowlisted quota fields through the shared adapter contract, and writes nothing
/// to stdout so the user's existing status-line command keeps its output.
/// </summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            using var input = Console.OpenStandardInput();
            await ClaudeCodeStatusLineForwarder.RunAsync(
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
