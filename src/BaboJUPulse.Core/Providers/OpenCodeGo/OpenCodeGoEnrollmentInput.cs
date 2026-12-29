using System.Text;
using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// The entered values of an OpenCode Go **Account**. The key stays in its control: only
/// the check reads it, and it is never part of the request.
/// </summary>
public sealed class OpenCodeGoEnrollmentInput : EnrollmentInput
{
    public const string MissingKeyMessage = "Enter the OpenCode Go API key.";

    private readonly Func<string> _readKey;

    public OpenCodeGoEnrollmentInput(string alias, Func<string> readKey)
        : base(alias)
    {
        ArgumentNullException.ThrowIfNull(readKey);
        _readKey = readKey;
    }

    protected override string ConsentRequiredMessage =>
        "Consent is required before BaboJUPulse can store and use the key.";

    protected override EnrollmentInputError? CheckValues()
    {
        var key = _readKey();
        if (string.IsNullOrEmpty(key))
        {
            return new(EnrollmentInputField.Key, MissingKeyMessage);
        }

        if (Encoding.UTF8.GetByteCount(key) > ProviderSecret.MaximumSecretBytes)
        {
            return new(EnrollmentInputField.Key, "The API key is too long.");
        }

        return key.Any(char.IsControl) || key.Any(char.IsWhiteSpace)
            ? new(
                EnrollmentInputField.Key,
                "The API key contains whitespace or control characters. Paste only the key value.")
            : null;
    }

    protected override Dictionary<string, string> CreateSettings() => new(StringComparer.Ordinal);
}
