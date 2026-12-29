using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public readonly record struct QuotaAccountId(Guid Value)
{
    public static QuotaAccountId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D", CultureInfo.InvariantCulture);
}
