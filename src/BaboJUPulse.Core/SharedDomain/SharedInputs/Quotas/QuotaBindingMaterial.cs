using System.Globalization;
using System.Text;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Opaque in-memory material that identifies a verified provider binding. It can
/// contain provider user or workspace identifiers, so it is never persisted, logged,
/// or rendered. Only a keyed fingerprint derived from it is stored.
/// </summary>
public sealed class QuotaBindingMaterial
{
    private readonly string _canonicalValue;

    private QuotaBindingMaterial(string canonicalValue) => _canonicalValue = canonicalValue;

    internal string CanonicalValue => _canonicalValue;

    /// <summary>
    /// Builds a canonical, length-prefixed encoding so adjacent identifier values
    /// cannot collide by concatenation. Empty parts are rejected rather than treated
    /// as an absent identity.
    /// </summary>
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
