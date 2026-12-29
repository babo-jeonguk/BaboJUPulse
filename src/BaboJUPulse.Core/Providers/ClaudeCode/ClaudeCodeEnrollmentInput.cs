using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>The entered values of a Claude Code **Account**.</summary>
public sealed class ClaudeCodeEnrollmentInput : EnrollmentInput
{
    private readonly string _configDirectory;

    public ClaudeCodeEnrollmentInput(string alias, string configDirectory)
        : base(alias)
    {
        ArgumentNullException.ThrowIfNull(configDirectory);
        _configDirectory = configDirectory;
    }

    protected override string ConsentRequiredMessage =>
        "Consent is required before BaboJUPulse can start Claude Code.";

    protected override EnrollmentInputError? CheckValues() =>
        string.IsNullOrWhiteSpace(_configDirectory) ||
        !Path.IsPathFullyQualified(_configDirectory) ||
        !Directory.Exists(_configDirectory)
            ? new(
                EnrollmentInputField.ContextDirectory,
                "Select an existing absolute Claude Code configuration directory for this account.")
            : null;

    protected override Dictionary<string, string> CreateSettings() =>
        new(StringComparer.Ordinal)
        {
            [ClaudeCodeProviderComposition.ConfigDirectoryKey] = _configDirectory,
        };
}
