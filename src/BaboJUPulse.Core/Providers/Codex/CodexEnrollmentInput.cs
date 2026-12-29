using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// The entered values of a Codex **Account**. It also reads the same values from a saved
/// configuration; shared account code never reads these keys.
/// </summary>
public sealed class CodexEnrollmentInput : EnrollmentInput
{
    private readonly string _executablePath;
    private readonly string? _codexHome;

    public CodexEnrollmentInput(string alias, string executablePath, string? codexHome)
        : base(alias)
    {
        ArgumentNullException.ThrowIfNull(executablePath);
        _executablePath = executablePath;
        _codexHome = codexHome;
    }

    protected override string ConsentRequiredMessage =>
        "Consent is required before BaboJUPulse can start the Codex app server.";

    public static AccountEnrollmentRequest FromConfiguration(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new AccountEnrollmentRequest(
            configuration.Alias,
            consentGranted: true,
            configuration.ProviderSettings);
    }

    public static string? GetExecutablePath(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.ProviderSettings.GetValueOrDefault(CodexProviderComposition.ExecutablePathKey);
    }

    public static string? GetCodexHome(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.ProviderSettings.GetValueOrDefault(CodexProviderComposition.CodexHomeKey);
    }

    protected override EnrollmentInputError? CheckValues()
    {
        if (string.IsNullOrWhiteSpace(_executablePath) ||
            !Path.IsPathFullyQualified(_executablePath) ||
            !File.Exists(_executablePath))
        {
            return new(
                EnrollmentInputField.ExecutablePath,
                "Select an existing absolute path to the Windows-native Codex executable.");
        }

        if (!string.Equals(Path.GetExtension(_executablePath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            return new(EnrollmentInputField.ExecutablePath, "Select a Windows-native .exe Codex executable.");
        }

        return _codexHome is { } home && (!Path.IsPathFullyQualified(home) || !Directory.Exists(home))
            ? new(
                EnrollmentInputField.ContextDirectory,
                "The Codex home must be an existing absolute directory, or blank.")
            : null;
    }

    protected override Dictionary<string, string> CreateSettings()
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CodexProviderComposition.ExecutablePathKey] = _executablePath,
        };

        if (!string.IsNullOrWhiteSpace(_codexHome))
        {
            settings[CodexProviderComposition.CodexHomeKey] = _codexHome;
        }

        return settings;
    }
}
