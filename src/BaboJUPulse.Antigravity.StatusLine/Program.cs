using BaboJUPulse.Core.Providers.Antigravity;

namespace BaboJUPulse.Antigravity.StatusLine;

/// <summary>Writes nothing to stdout, so that the user's status line keeps its output.</summary>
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
