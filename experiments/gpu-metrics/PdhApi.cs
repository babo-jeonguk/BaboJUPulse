using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GpuMetricsProbe;

public static class PdhStatus
{
    public const uint Success = 0x00000000;
    public const uint CStatusValidData = 0x00000000;
    public const uint CStatusNewData = 0x00000001;
    public const uint MoreData = 0x800007D2;
    public const uint NoData = 0x800007D5;
    public const uint InvalidArgument = 0xC0000BBD;
    public const uint CStatusNoInstance = 0x800007D1;
    public const uint CStatusInvalidData = 0xC0000BBA;
    public const uint CStatusNoObject = 0xC0000BB8;
    public const uint CStatusNoCounter = 0xC0000BB9;

    public static string Describe(uint status) => status switch
    {
        Success => "PDH_CSTATUS_VALID_DATA",
        CStatusNewData => "PDH_CSTATUS_NEW_DATA",
        MoreData => "PDH_MORE_DATA",
        NoData => "PDH_NO_DATA",
        InvalidArgument => "PDH_INVALID_ARGUMENT",
        CStatusNoInstance => "PDH_CSTATUS_NO_INSTANCE",
        CStatusInvalidData => "PDH_CSTATUS_INVALID_DATA",
        CStatusNoObject => "PDH_CSTATUS_NO_OBJECT",
        CStatusNoCounter => "PDH_CSTATUS_NO_COUNTER",
        _ => "unknown",
    };
}

public static class PdhFormats
{
    public const uint Real = 0x00000200;
    public const uint Large = 0x00000400;
    public const uint NoScale = 0x00001000;
    public const uint NoCap100 = 0x00008000;
    public const uint Utilization = Real | NoScale | NoCap100;
    public const uint Bytes = Large | NoScale;
}

public readonly record struct PdhFormattedItem(
    string Name,
    uint Status,
    double DoubleValue,
    long LargeValue);

public sealed class PdhArrayResult
{
    public PdhArrayResult(
        uint status,
        IReadOnlyList<PdhFormattedItem> items,
        uint bufferSize,
        uint itemCount,
        string? failure)
    {
        Status = status;
        Items = items;
        BufferSize = bufferSize;
        ItemCount = itemCount;
        Failure = failure;
    }

    public uint Status { get; }

    public IReadOnlyList<PdhFormattedItem> Items { get; }

    public uint BufferSize { get; }

    public uint ItemCount { get; }

    public string? Failure { get; }

    public bool IsSuccess => Status == PdhStatus.Success && Failure is null;
}

public sealed class PdhQuery : IDisposable
{
    private readonly SafePdhQueryHandle _handle;
    private bool _disposed;

    private PdhQuery(SafePdhQueryHandle handle) => _handle = handle;

    public static uint TryOpen(out PdhQuery? query)
    {
        uint status = PdhNative.PdhOpenQuery(null, IntPtr.Zero, out IntPtr handle);
        if (status != PdhStatus.Success || handle == IntPtr.Zero)
        {
            query = null;
            return status;
        }

        query = new PdhQuery(new SafePdhQueryHandle(handle));
        return PdhStatus.Success;
    }

    public uint AddEnglishCounter(string path, out IntPtr counter) =>
        PdhNative.PdhAddEnglishCounter(_handle.DangerousGetHandle(), path, IntPtr.Zero, out counter);

    public uint AddLocalizedCounter(string path, out IntPtr counter) =>
        PdhNative.PdhAddCounter(_handle.DangerousGetHandle(), path, IntPtr.Zero, out counter);

    public uint Collect() => PdhNative.PdhCollectQueryData(_handle.DangerousGetHandle());

    public static PdhArrayResult GetFormattedArray(IntPtr counter, uint format)
    {
        if (counter == IntPtr.Zero)
        {
            return Failure(PdhStatus.InvalidArgument, "counter handle is zero");
        }

        uint size = 0;
        uint itemCount = 0;
        uint status = PdhNative.PdhGetFormattedCounterArray(
            counter,
            format,
            ref size,
            out itemCount,
            IntPtr.Zero);

        if (status == PdhStatus.Success)
        {
            return new PdhArrayResult(status, [], size, itemCount, null);
        }

        if (status != PdhStatus.MoreData)
        {
            return Failure(status, null);
        }

        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (size == 0)
            {
                return Failure(PdhStatus.MoreData, "required buffer size is zero");
            }

            int allocationSize;
            try
            {
                allocationSize = checked((int)size);
            }
            catch (OverflowException)
            {
                return Failure(PdhStatus.MoreData, "required buffer size does not fit in Int32");
            }

            IntPtr buffer = Marshal.AllocHGlobal(allocationSize);
            try
            {
                uint actualSize = size;
                status = PdhNative.PdhGetFormattedCounterArray(
                    counter,
                    format,
                    ref actualSize,
                    out itemCount,
                    buffer);

                if (status == PdhStatus.Success)
                {
                    List<PdhFormattedItem> items = ParseItems(buffer, itemCount);
                    return new PdhArrayResult(status, items, actualSize, itemCount, null);
                }

                if (status != PdhStatus.MoreData && status != PdhStatus.InvalidArgument)
                {
                    return Failure(status, null);
                }

                // The provider may have grown between the size query and the data
                // query. The documented contract says not to trust the returned
                // size after a short buffer, so query the required size again.
                size = 0;
                itemCount = 0;
                status = PdhNative.PdhGetFormattedCounterArray(
                    counter,
                    format,
                    ref size,
                    out itemCount,
                    IntPtr.Zero);

                if (status == PdhStatus.Success)
                {
                    return new PdhArrayResult(status, [], size, itemCount, null);
                }

                if (status != PdhStatus.MoreData)
                {
                    return Failure(status, null);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return Failure(PdhStatus.MoreData, "buffer did not stabilize after four attempts");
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

    private static PdhArrayResult Failure(uint status, string? failure) =>
        new(status, [], 0, 0, failure ?? $"PDH status 0x{status:X8}");

    private static List<PdhFormattedItem> ParseItems(IntPtr buffer, uint itemCount)
    {
        if (IntPtr.Size != 8)
        {
            throw new PlatformNotSupportedException("The probe expects a 64-bit process.");
        }

        int itemSize = Marshal.SizeOf<PdhFormattedItemNative>();
        if (itemSize != 24)
        {
            throw new InvalidOperationException(
                $"Unexpected PDH_FMT_COUNTERVALUE_ITEM_W size: {itemSize} bytes.");
        }

        var items = new List<PdhFormattedItem>(checked((int)Math.Min(itemCount, 4096)));
        for (uint index = 0; index < itemCount; index++)
        {
            int offset = checked((int)(index * (uint)itemSize));
            IntPtr itemPointer = IntPtr.Add(buffer, offset);
            PdhFormattedItemNative native = Marshal.PtrToStructure<PdhFormattedItemNative>(itemPointer);
            string name = Marshal.PtrToStringUni(native.Name) ?? string.Empty;
            items.Add(new PdhFormattedItem(
                name,
                native.Value.CStatus,
                native.Value.DoubleValue,
                native.Value.LargeValue));
        }

        return items;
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

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddCounterW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint PdhAddCounter(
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
