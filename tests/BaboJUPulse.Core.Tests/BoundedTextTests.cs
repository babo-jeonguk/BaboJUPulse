using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.Core.Tests;

public sealed class BoundedTextTests
{
    [Fact]
    public void StopsAtTheFirstNullTerminator()
    {
        var value = BoundedText.ReadNullTerminated("Intel UHD\0trailing data".AsSpan());

        Assert.Equal("Intel UHD", value);
    }

    [Fact]
    public void ReturnsTheWholeFieldWhenNoNullTerminatorExists()
    {
        var value = BoundedText.ReadNullTerminated("Intel UHD Graphics".AsSpan());

        Assert.Equal("Intel UHD Graphics", value);
    }

    [Fact]
    public void LeadingNullReturnsAnEmptyString()
    {
        var value = BoundedText.ReadNullTerminated("\0tail".AsSpan());

        Assert.Equal(string.Empty, value);
    }

    [Fact]
    public void EmptyFieldReturnsAnEmptyString()
    {
        var value = BoundedText.ReadNullTerminated(ReadOnlySpan<char>.Empty);

        Assert.Equal(string.Empty, value);
    }

    [Fact]
    public void NonzeroBytesAfterTheTerminatorDoNotLeakIntoTheResult()
    {
        var text = "Intel UHD Graphics";
        var field = new char[128];
        text.AsSpan().CopyTo(field);
        field[text.Length] = '\0';
        for (var index = text.Length + 1; index < field.Length; index++)
        {
            field[index] = (char)(index + 1);
        }

        var value = BoundedText.ReadNullTerminated(field);

        Assert.Equal(text, value);
    }
}
