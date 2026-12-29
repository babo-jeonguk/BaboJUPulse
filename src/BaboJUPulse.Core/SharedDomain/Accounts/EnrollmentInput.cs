using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

public enum EnrollmentInputField
{
    Alias,
    ExecutablePath,
    ContextDirectory,
    Key,
    Consent,
}

public sealed record EnrollmentInputError(EnrollmentInputField Field, string Message);

public abstract class EnrollmentInput
{
    private readonly string _alias;

    protected EnrollmentInput(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        _alias = alias;
    }

    protected abstract string ConsentRequiredMessage { get; }

    public EnrollmentInputError? Check(bool consentGranted) =>
        CheckAlias() ??
        CheckValues() ??
        (consentGranted ? null : new(EnrollmentInputField.Consent, ConsentRequiredMessage));

    /// <summary>Call it only after the user gave consent. It does not check that.</summary>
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
