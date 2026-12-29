using BaboJUPulse.Core.Providers.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityIdentityTests : AntigravityCaptureTestBase
{
    [Fact]
    public void EmailMarkerIsDeterministicAndEnrollmentScoped()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var salt = AntigravityIdentityMarker.CreateSalt();
        var first = AntigravityIdentityMarker.Create(generation, context, salt, "developer@example.com");
        var same = AntigravityIdentityMarker.Create(generation, context, salt, "developer@example.com");
        var otherEmail = AntigravityIdentityMarker.Create(generation, context, salt, "other@example.com");
        var otherEnrollment = AntigravityIdentityMarker.Create(
            Guid.NewGuid(),
            context,
            salt,
            "developer@example.com");
        var otherSalt = AntigravityIdentityMarker.Create(
            generation,
            context,
            AntigravityIdentityMarker.CreateSalt(),
            "developer@example.com");

        Assert.Equal(first, same);
        Assert.NotEqual(first, otherEmail);
        Assert.NotEqual(first, otherEnrollment);
        Assert.NotEqual(first, otherSalt);
        Assert.True(AntigravityIdentityMarker.Matches(first, same));
        Assert.False(AntigravityIdentityMarker.Matches(first, otherEmail));
    }

    [Theory]
    [InlineData("developer@example.com", "developer@example.com")]
    [InlineData(" Developer@Example.COM ", "developer@example.com")]
    public void ValidEmailNormalizesToInvariantLowercase(string input, string expected)
    {
        Assert.True(AntigravityIdentityMarker.TryNormalizeEmail(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("missing-at-sign")]
    [InlineData("@example.com")]
    [InlineData("developer@")]
    [InlineData("a@b@c")]
    [InlineData("developer name@example.com")]
    public void InvalidEmailIsRejected(string? input)
    {
        Assert.False(AntigravityIdentityMarker.TryNormalizeEmail(input, out _));
    }

    [Fact]
    public async Task RawEmailAndConversationIdentifierAreNeverPersisted()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, _) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            email: "Developer@Example.com",
            conversationId: "private-conversation-id",
            quota: FractionalQuota));

        var snapshot = SnapshotText(generation);
        var marker = MarkerText(generation);
        Assert.DoesNotContain("developer@example.com", snapshot, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private-conversation-id", snapshot, StringComparison.Ordinal);
        Assert.DoesNotContain("developer@example.com", marker, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"identityMarker\"", marker, StringComparison.Ordinal);
        Assert.Contains("\"identitySalt\"", marker, StringComparison.Ordinal);
        Assert.Contains("\"producer\"", snapshot, StringComparison.Ordinal);
    }
}
