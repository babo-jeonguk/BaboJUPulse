namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// OpenCode Go-specific request bounds. The destinations are fixed; this type does not
/// accept a base address, proxy, redirect policy, or certificate callback.
/// </summary>
public sealed record OpenCodeGoProviderOptions
{
    public const int DefaultMaximumResponseBytes = 64 * 1024;

    public static readonly Uri UsageEndpoint =
        new("https://opencode.ai/inference/go/v1/usage", UriKind.Absolute);

    /// <summary>
    /// The address the Console's own Go page reads. It is not publicly documented.
    /// </summary>
    public static readonly Uri ConsoleStatusEndpoint =
        new("https://opencode.ai/console/api/go/status", UriKind.Absolute);

    /// <summary>
    /// The Console gets a short budget so the usage endpoint still has time to answer.
    /// </summary>
    public static readonly TimeSpan ConsoleTimeout = TimeSpan.FromSeconds(3);

    public OpenCodeGoProviderOptions(
        TimeSpan? operationTimeout = null,
        TimeSpan? connectTimeout = null,
        int? maximumResponseBytes = null)
    {
        OperationTimeout = operationTimeout ?? TimeSpan.FromSeconds(30);
        ConnectTimeout = connectTimeout ?? TimeSpan.FromSeconds(10);
        MaximumResponseBytes = maximumResponseBytes ?? DefaultMaximumResponseBytes;

        if (OperationTimeout <= TimeSpan.Zero || OperationTimeout > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(
                nameof(operationTimeout),
                "The operation timeout must be positive and bounded.");
        }

        if (ConnectTimeout <= TimeSpan.Zero || ConnectTimeout > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(connectTimeout),
                "The connect timeout must be positive and bounded.");
        }

        if (MaximumResponseBytes < 1024 || MaximumResponseBytes > 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumResponseBytes),
                "The response bound is outside the supported range.");
        }
    }

    public TimeSpan OperationTimeout { get; }

    public TimeSpan ConnectTimeout { get; }

    public int MaximumResponseBytes { get; }
}
