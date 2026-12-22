namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// Whether a passive source has delivered anything to one local capture. It says only that
/// the local path works: not which subscription sent the data, nor how fresh its quota is.
/// </summary>
public enum PassiveReceiptStatus
{
    Waiting,
    Received,
    Conflict,
    Unavailable,
}
