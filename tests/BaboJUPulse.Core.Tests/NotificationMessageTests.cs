using BaboJUPulse.Core.SharedDomain.Notifications;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationMessageTests
{
    [Fact]
    public void MessageTextIsBoundedAndStripsControlCharacters()
    {
        var message = new NotificationMessage(
            "Title\u0001 with\ncontrol",
            new string('x', 400) + "\r\n",
            NotificationSeverity.Warning);

        Assert.DoesNotContain('\u0001', message.Title);
        Assert.DoesNotContain('\n', message.Title);
        Assert.True(message.Body.Length <= NotificationMessage.MaximumBodyLength);
        Assert.Equal(NotificationSeverity.Warning, message.Severity);
    }
}
