using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>The entered value that an enrollment check rejected.</summary>
public enum EnrollmentInputField
{
    Alias,
    ExecutablePath,
    ContextDirectory,
    Key,
    Consent,
}

/// <summary>
/// The first rejected value and the sentence that tells the user what to correct.
/// </summary>
public sealed record EnrollmentInputError(EnrollmentInputField Field, string Message);

/// <summary>
/// The values that a user enters for one new **Account**. Each provider defines its own
/// input, checks it, and turns it into the shared request. The provider composition checks
/// the request again when it enrolls.
/// </summary>
public abstract class EnrollmentInput
{
    private readonly string _alias;

    protected EnrollmentInput(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        _alias = alias;
    }

    protected abstract string ConsentRequiredMessage { get; }

    /// <summary>Checks the alias, then the values of the provider, then the consent.</summary>
    public EnrollmentInputError? Check(bool consentGranted) =>
        CheckAlias() ??
        CheckValues() ??
        (consentGranted ? null : new(EnrollmentInputField.Consent, ConsentRequiredMessage));

    /// <summary>Creates the request of a user who gave consent.</summary>
    public AccountEnrollmentRequest CreateRequest() =>
        new(_alias, consentGranted: true, CreateSettings());

    protected abstract EnrollmentInputError? CheckValues();

    protected abstract Dictionary<string, string> CreateSettings();

    private EnrollmentInputError? CheckAlias()
    {
        if (string.IsNullOrWhiteSpace(_alias))
        {
            return new(EnrollmentInputField.Alias, "Enter an account alias.");
        }

        return _alias.Length > QuotaAccount.MaximumAliasLength
            ? new(EnrollmentInputField.Alias, "The account alias is too long.")
            : null;
    }
}
