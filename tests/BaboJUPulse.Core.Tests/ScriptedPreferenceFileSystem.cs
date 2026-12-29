using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// The physical preference file operations with a hook before or after each one.
/// </summary>
internal sealed class ScriptedPreferenceFileSystem : IPreferenceFileSystem
{
    private readonly PhysicalPreferenceFileSystem _inner = PhysicalPreferenceFileSystem.Instance;

    internal Action? BeforeCreateDirectory { get; init; }

    internal Action? BeforeWrite { get; init; }

    internal Action? AfterWrite { get; init; }

    internal Func<PreferenceFileReadResult, PreferenceFileReadResult>? AfterRead { get; init; }

    internal Action? BeforeReplace { get; init; }

    internal Action? AfterReplace { get; init; }

    internal Action? BeforeDelete { get; init; }

    internal Action? AfterDelete { get; init; }

    internal List<string> Written { get; } = [];

    internal List<(string Path, int MaximumBytes)> Reads { get; } = [];

    internal List<string> Deleted { get; } = [];

    public async Task<PreferenceFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        Reads.Add((path, maximumBytes));
        var result = await _inner.ReadAllTextAsync(path, maximumBytes, cancellationToken).ConfigureAwait(false);
        return AfterRead is null ? result : AfterRead(result);
    }

    public async Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken)
    {
        BeforeWrite?.Invoke();
        Written.Add(path);
        await _inner.WriteAllTextAsync(path, text, cancellationToken).ConfigureAwait(false);
        AfterWrite?.Invoke();
    }

    public void MoveReplace(string sourcePath, string destinationPath)
    {
        BeforeReplace?.Invoke();
        _inner.MoveReplace(sourcePath, destinationPath);
        AfterReplace?.Invoke();
    }

    public void Delete(string path)
    {
        Deleted.Add(path);
        BeforeDelete?.Invoke();
        _inner.Delete(path);
        AfterDelete?.Invoke();
    }

    public void CreateDirectory(string path)
    {
        BeforeCreateDirectory?.Invoke();
        _inner.CreateDirectory(path);
    }
}
