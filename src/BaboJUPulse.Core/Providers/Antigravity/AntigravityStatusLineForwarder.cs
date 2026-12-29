namespace BaboJUPulse.Core.Providers.Antigravity;

public static class AntigravityStatusLineForwarder
{
    private const string CaptureOption = "--capture";
    private const string ContextOption = "--context";

    /// <summary>
    /// Invalid arguments and malformed input do nothing, silently, so that the user's status line stays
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
