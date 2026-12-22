using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// One immutable setup check: the account's capture receipt and, unless data already
/// arrived, the classified settings state. No settings file content is carried.
/// </summary>
public sealed record ClaudeCodeSetupSample(
    PassiveReceiptStatus Receipt,
    ClaudeCodeSettingsState? SettingsState);
