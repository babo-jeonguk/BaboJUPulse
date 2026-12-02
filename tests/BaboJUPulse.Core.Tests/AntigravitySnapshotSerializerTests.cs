using System.Text;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravitySnapshotSerializerTests
{
    [Fact]
    public void DangerousOptionalTextIsDroppedWithoutDiscardingTheSnapshot()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var json = $$"""
            {
              "version": 1,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}",
              "identityState": "matched",
              "identityMarker": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
              "producer": "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
              "cliVersion": "1.4.5/private",
              "planTier": "Pro\u0001Bad",
              "sequence": 1,
              "lastReceivedAt": "2026-01-01T12:00:00.0000000+00:00",
              "contentReceivedAt": "2026-01-01T12:00:00.0000000+00:00",
              "conflict": false,
              "windows": [
                { "id": "gemini-weekly", "remainingFraction": 0.5, "resetsAt": "2026-07-06T07:50:32.0000000+00:00" }
              ]
            }
            """;

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(
                Encoding.UTF8.GetBytes(json),
                out var snapshot));
        Assert.NotNull(snapshot);
        Assert.Null(snapshot.PlanTier);
        Assert.Null(snapshot.CliVersion);
        Assert.Single(snapshot.Windows);
    }
}
