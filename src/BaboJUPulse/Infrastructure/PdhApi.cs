using System.Runtime.InteropServices;
using BaboJUPulse.Core.Metrics;
using Microsoft.Win32.SafeHandles;

namespace BaboJUPulse.Infrastructure;

internal static class PdhStatus
{
    internal const uint Success = 0x00000000;
    internal const uint CStatusValidData = 0x00000000;
    internal const uint CStatusNewData = 0x00000001;
    internal const uint MoreData = 0x800007D2;
    internal const uint InvalidArgument = 0xC0000BBD;
    internal const uint CStatusNoInstance = 0x800007D1;

    internal static GpuCounterItemStatus MapItemStatus(uint status) => status switch
    {
        CStatusValidData => GpuCounterItemStatus.ValidData,
        CStatusNewData => GpuCounterItemStatus.NewData,
        CStatusNoInstance => GpuCounterItemStatus.NoInstance,
        _ => GpuCounterItemStatus.InvalidData,
    };
}

internal static class PdhFormats
{
    internal const uint Real = 0x00000200;
    internal const uint Large = 0x00000400;
    internal const uint NoScale = 0x00001000;
    internal const uint NoCap100 = 0x00008000;
    internal const uint Utilization = Real | NoScale | NoCap100;
    internal const uint Bytes = Large | NoScale;
}

internal readonly record struct PdhFormattedItem(
    string Name,
    uint Status,
    double DoubleValue,
    long LargeValue);

internal sealed record PdhArrayReadResult
{
    private PdhArrayReadResult(bool isSuccess, IReadOnlyList<PdhFormattedItem> items)
    {
        IsSuccess = isSuccess;
        Items = items;
    }

    public bool IsSuccess { get; }

    public IReadOnlyList<PdhFormattedItem> Items { get; }

    public static PdhArrayReadResult Success(IReadOnlyList<PdhFormattedItem> items) => new(true, items);

    public static PdhArrayReadResult Failure() => new(false, Array.Empty<PdhFormattedItem>());
}

internal sealed class PdhQuery : IDisposable
{
    private const int MaximumAttempts = 4;
    private const int MaximumItems = 16_384;
    private const int MaximumBufferBytes = 16 * 1024 * 1024;
    private const int MaximumInstanceNameLength = 1024;
    private readonly SafePdhQueryHandle _handle;
    private bool _disposed;

    private PdhQuery(SafePdhQueryHandle handle) => _handle = handle;

    public static uint TryOpen(out PdhQuery? query)
    {
        var status = PdhNative.PdhOpenQuery(null, IntPtr.Zero, out var handle);
        if (status != PdhStatus.Success || handle == IntPtr.Zero)
        {
            query = null;
            return status;
        }

        query = new PdhQuery(new SafePdhQueryHandle(handle));
        return PdhStatus.Success;
    }

    public uint AddEnglishCounter(string path, out IntPtr counter)
    {
        ArgumentNullException.ThrowIfNull(path);
        return PdhNative.PdhAddEnglishCounter(_handle.DangerousGetHandle(), path, IntPtr.Zero, out counter);
    }

    public uint Collect() => PdhNative.PdhCollectQueryData(_handle.DangerousGetHandle());

    public static PdhArrayReadResult GetFormattedArray(IntPtr counter, uint format)
    {
        if (counter == IntPtr.Zero)
        {
            return PdhArrayReadResult.Failure();
        }

        if (!TryGetRequiredBuffer(counter, format, out var size, out var itemCount))
        {
            return PdhArrayReadResult.Failure();
        }

        if (size == 0 && itemCount == 0)
        {
            return PdhArrayReadResult.Success(Array.Empty<PdhFormattedItem>());
        }

        for (var attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            if (size == 0 || size > MaximumBufferBytes || itemCount > MaximumItems)
            {
                return PdhArrayReadResult.Failure();
            }

            var buffer = AllocateBuffer(size);
            if (buffer == IntPtr.Zero)
            {
                return PdhArrayReadResult.Failure();
            }

            try
            {
                var actualSize = size;
                var status = PdhNative.PdhGetFormattedCounterArray(
                    counter,
                    format,
                    ref actualSize,
                    out itemCount,
                    buffer);

                if (status == PdhStatus.Success)
                {
                    return TryParseItems(buffer, itemCount, out var items)
                        ? PdhArrayReadResult.Success(items)
                        : PdhArrayReadResult.Failure();
                }

                if (status != PdhStatus.MoreData && status != PdhStatus.InvalidArgument)
                {
                    return PdhArrayReadResult.Failure();
                }

                if (!TryGetRequiredBuffer(counter, format, out size, out itemCount))
                {
                    return PdhArrayReadResult.Failure();
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return PdhArrayReadResult.Failure();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _handle.Dispose();
        _disposed = true;
    }

    private static bool TryGetRequiredBuffer(IntPtr counter, uint format, out uint size, out uint itemCount)
    {
        size = 0;
        itemCount = 0;
        var status = PdhNative.PdhGetFormattedCounterArray(
            counter,
            format,
            ref size,
            out itemCount,
            IntPtr.Zero);

        if (status == PdhStatus.Success)
        {
            return true;
        }

        return status == PdhStatus.MoreData &&
            size > 0 &&
            size <= MaximumBufferBytes &&
            itemCount <= MaximumItems;
    }

    private static IntPtr AllocateBuffer(uint size)
    {
        try
        {
            return Marshal.AllocHGlobal(checked((int)size));
        }
        catch (OverflowException)
        {
            return IntPtr.Zero;
        }
    }

    private static bool TryParseItems(IntPtr buffer, uint itemCount, out IReadOnlyList<PdhFormattedItem> items)
    {
        items = Array.Empty<PdhFormattedItem>();
        if (IntPtr.Size != 8 || itemCount > MaximumItems)
        {
            return false;
        }

        var itemSize = Marshal.SizeOf<PdhFormattedItemNative>();
        if (itemSize != 24)
        {
            return false;
        }

        var parsed = new List<PdhFormattedItem>(checked((int)itemCount));
        for (uint index = 0; index < itemCount; index++)
        {
            var pointer = IntPtr.Add(buffer, checked((int)(index * (uint)itemSize)));
            var native = Marshal.PtrToStructure<PdhFormattedItemNative>(pointer);
            parsed.Add(new PdhFormattedItem(
                Marshal.PtrToStringUni(native.Name, MaximumInstanceNameLength) ?? string.Empty,
                native.Value.CStatus,
                native.Value.DoubleValue,
                native.Value.LargeValue));
        }

        items = parsed;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFormattedItemNative
    {
        public IntPtr Name;
        public PdhCounterValueNative Value;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct PdhCounterValueNative
    {
        [FieldOffset(0)]
        public uint CStatus;

        [FieldOffset(8)]
        public double DoubleValue;

        [FieldOffset(8)]
        public long LargeValue;
    }
}

internal sealed class SafePdhQueryHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafePdhQueryHandle(IntPtr handle)
        : base(ownsHandle: true) => SetHandle(handle);

    protected override bool ReleaseHandle() =>
        PdhNative.PdhCloseQuery(handle) == PdhStatus.Success;
}

internal static partial class PdhNative
{
    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint PdhOpenQuery(
        string? dataSource,
        IntPtr userData,
        out IntPtr query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint PdhAddEnglishCounter(
        IntPtr query,
        string fullCounterPath,
        IntPtr userData,
        out IntPtr counter);

    [LibraryImport("pdh.dll")]
    internal static partial uint PdhCollectQueryData(IntPtr query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    internal static partial uint PdhGetFormattedCounterArray(
        IntPtr counter,
        uint format,
        ref uint bufferSize,
        out uint itemCount,
        IntPtr itemBuffer);

    [LibraryImport("pdh.dll")]
    internal static partial uint PdhCloseQuery(IntPtr query);
}
