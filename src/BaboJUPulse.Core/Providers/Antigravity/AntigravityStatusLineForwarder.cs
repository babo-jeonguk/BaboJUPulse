using System.IO;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// Shared bounded stdin-to-snapshot contract used by the Windows forwarding helper and
/// its tests. It emits nothing, performs no network or credential operation, and writes
/// only when the named capture generation and context marker are active and the
/// documented email matches the enrollment-scoped comparison marker.
/// </summary>
public static class AntigravityStatusLineForwarder
{
    private const string CaptureOption = "--capture";
    private const string ContextOption = "--context";

    /// <summary>
    /// Reads one status-line payload and writes the allowlisted local evidence. Invalid
    /// arguments or malformed input are a silent no-op so the user's status line remains
    /// intact.
    /// </summary>
    public static async Task RunAsync(
        Stream standardInput,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(standardInput);
        ArgumentNullException.ThrowIfNull(arguments);

        if (!TryReadCaptureArguments(arguments, out var generation, out var contextMarker))
        {
            return;
        }

        AntigravityCaptureStore store;
        try
        {
            store = AntigravityCaptureStore.CreateDefault(TimeProvider.System);
        }
        catch (InvalidOperationException)
        {
            return;
        }

        await RunAsync(standardInput, generation, contextMarker, store, cancellationToken)
            .ConfigureAwait(false);
    }

    internal static async Task RunAsync(
        Stream standardInput,
        Guid generation,
        Guid contextMarker,
        AntigravityCaptureStore store,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);

        var parseResult = await AntigravityStatusLineParser
            .ReadAsync(standardInput, cancellationToken)
            .ConfigureAwait(false);
        if (parseResult.Outcome == AntigravityParseOutcome.Malformed)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var receivedAt = store.GetUtcNow();
        _ = store.Write(generation, contextMarker, parseResult, receivedAt);
    }

    internal static bool TryReadCaptureArguments(
        IReadOnlyList<string> arguments,
        out Guid generation,
        out Guid contextMarker)
    {
        generation = Guid.Empty;
        contextMarker = Guid.Empty;
        if (arguments.Count != 4)
        {
            return false;
        }

        Guid? capture = null;
        Guid? context = null;
        for (var index = 0; index < arguments.Count; index += 2)
        {
            var option = arguments[index];
            if (!Guid.TryParseExact(arguments[index + 1], "D", out var value))
            {
                return false;
            }

            if (string.Equals(option, CaptureOption, StringComparison.Ordinal) && capture is null)
            {
                capture = value;
            }
            else if (string.Equals(option, ContextOption, StringComparison.Ordinal) && context is null)
            {
                context = value;
            }
            else
            {
                return false;
            }
        }

        if (capture is not { } captureValue || context is not { } contextValue)
        {
            return false;
        }

        generation = captureValue;
        contextMarker = contextValue;
        return true;
    }
}
