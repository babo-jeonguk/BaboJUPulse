namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// The caller owns the returned buffer and must zero it after use. Implementations do not cache the
/// secret.
/// </summary>
public interface IProviderSecretReader
{
    byte[]? Read();
}
