using System.Globalization;
using System.Text;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>Can contain provider user or workspace identifiers. Never persist, log, or render it.</summary>
public sealed class QuotaBindingMaterial
{
    private readonly string _canonicalValue;

    private QuotaBindingMaterial(string canonicalValue) => _canonicalValue = canonicalValue;

    internal string CanonicalValue => _canonicalValue;

    public static QuotaBindingMaterial FromStableParts(params string[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Length == 0)
        {
            throw new ArgumentException("At least one binding part is required.", nameof(parts));
        }

        var builder = new StringBuilder("v1");
        foreach (var part in parts)
        {
            if (string.IsNullOrWhiteSpace(part))
            {
                throw new ArgumentException("A binding part cannot be empty.", nameof(parts));
            }

            builder.Append('|');
            builder.Append(part.Length.ToString(CultureInfo.InvariantCulture));
            builder.Append(':');
            builder.Append(part);
        }

        return new QuotaBindingMaterial(builder.ToString());
    }

    public override string ToString() => "[binding material]";
}
