using System.Collections;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// An account list that stops the session when it is read after the reset has deleted the
/// preference file. This places the stop between the durable reset and its publication.
/// </summary>
internal sealed class StopAfterResetAccounts(
    AccountOrderEntry[] accounts,
    DisplayPreferencesSessionController session,
    string filePath) : IReadOnlyList<AccountOrderEntry>
{
    public int Count => accounts.Length;

    public AccountOrderEntry this[int index] => accounts[index];

    public IEnumerator<AccountOrderEntry> GetEnumerator()
    {
        if (!File.Exists(filePath))
        {
            session.Stop();
        }

        return accounts.AsEnumerable().GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
