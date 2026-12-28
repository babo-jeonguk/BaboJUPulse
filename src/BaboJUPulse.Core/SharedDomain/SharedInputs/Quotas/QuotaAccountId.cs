using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Opaque local identity for one configured <see cref="QuotaAccount"/>. It is not a
/// provider user identifier, workspace identifier, alias, or credential.
/// </summary>
public readonly record struct QuotaAccountId(Guid Value)
{
    public static QuotaAccountId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D", CultureInfo.InvariantCulture);
}
