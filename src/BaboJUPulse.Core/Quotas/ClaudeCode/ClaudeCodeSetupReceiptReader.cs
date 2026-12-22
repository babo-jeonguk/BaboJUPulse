namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Read-only setup view of one app-owned capture. It uses the store's own lock and
/// validation, contacts no provider, and never publishes or refreshes a quota observation.
/// </summary>
public sealed class ClaudeCodeSetupReceiptReader
{
    private readonly ClaudeCodeCaptureStore _store;

    public ClaudeCodeSetupReceiptReader(TimeProvider timeProvider, string? captureRootDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _store = new ClaudeCodeCaptureStore(
            captureRootDirectory ?? ClaudeCodeCapturePaths.CreateDefaultRoot(),
            timeProvider);
    }

    /// <summary>
    /// A receipt without quota windows still counts: Claude Code reports none before its
    /// first response. Enrollment creates the generation, so any receipt in it is new.
    /// </summary>
    public PassiveReceiptStatus Read(string captureGeneration, string captureContext)
    {
        if (!Guid.TryParse(captureGeneration, out var generation) ||
            !Guid.TryParse(captureContext, out var context))
        {
            return PassiveReceiptStatus.Unavailable;
        }

        var result = _store.Read(generation, context);
        return result switch
        {
            { Snapshot: not null } => PassiveReceiptStatus.Received,
            { Failure: QuotaFailureKind.NotAvailable or QuotaFailureKind.Transient } => PassiveReceiptStatus.Waiting,
            { Failure: QuotaFailureKind.Conflict } => PassiveReceiptStatus.Conflict,
            _ => PassiveReceiptStatus.Unavailable,
        };
    }
}
