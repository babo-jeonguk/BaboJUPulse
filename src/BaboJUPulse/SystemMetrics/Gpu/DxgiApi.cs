using System.Runtime.InteropServices;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.SystemMetrics.Gpu;

[StructLayout(LayoutKind.Sequential)]
internal struct LuidNative
{
    public uint LowPart;
    public int HighPart;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct DxgiAdapterDesc1
{
    public fixed char Description[128];
    public uint VendorId;
    public uint DeviceId;
    public uint SubSysId;
    public uint Revision;
    public nuint DedicatedVideoMemory;
    public nuint DedicatedSystemMemory;
    public nuint SharedSystemMemory;
    public LuidNative AdapterLuid;
    public uint Flags;
}

[ComImport]
[Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDxgiFactory1
{
    [PreserveSig]
    int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);

    [PreserveSig]
    int SetPrivateDataInterface(ref Guid name, IntPtr unknown);

    [PreserveSig]
    int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);

    [PreserveSig]
    int GetParent(ref Guid riid, out IntPtr parent);

    [PreserveSig]
    int EnumAdapters(uint adapter, out IntPtr output);

    [PreserveSig]
    int MakeWindowAssociation(IntPtr window, uint flags);

    [PreserveSig]
    int GetWindowAssociation(out IntPtr window);

    [PreserveSig]
    int CreateSwapChain(IntPtr device, IntPtr description, out IntPtr swapChain);

    [PreserveSig]
    int CreateSoftwareAdapter(IntPtr module, out IntPtr adapter);

    [PreserveSig]
    int EnumAdapters1(uint adapter, out IDxgiAdapter1 adapter1);

    [PreserveSig]
    int IsCurrent();
}

[ComImport]
[Guid("29038f61-3839-4626-91fd-086879011a05")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDxgiAdapter1
{
    [PreserveSig]
    int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);

    [PreserveSig]
    int SetPrivateDataInterface(ref Guid name, IntPtr unknown);

    [PreserveSig]
    int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);

    [PreserveSig]
    int GetParent(ref Guid riid, out IntPtr parent);

    [PreserveSig]
    int EnumOutputs(uint output, out IntPtr output1);

    [PreserveSig]
    int GetDesc(out IntPtr description);

    [PreserveSig]
    int CheckInterfaceSupport(ref Guid interfaceName, out long umdVersion);

    [PreserveSig]
    int GetDesc1(IntPtr description);
}

internal sealed record DxgiAdapterEnumerationResult(
    bool IsSuccess,
    IReadOnlyList<GpuAdapterDescriptor> Adapters)
{
    public static DxgiAdapterEnumerationResult Success(IReadOnlyList<GpuAdapterDescriptor> adapters) =>
        new(true, adapters);

    public static DxgiAdapterEnumerationResult Failure() =>
        new(false, Array.Empty<GpuAdapterDescriptor>());
}

internal static class DxgiAdapterEnumerator
{
    private const int ErrorNotFound = unchecked((int)0x887A0002);
    private const uint SoftwareAdapterFlag = 2;
    private const int ExpectedDescriptionSize = 312;

    public static DxgiAdapterEnumerationResult Enumerate()
    {
        var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        var result = DxgiNative.CreateDXGIFactory1(ref factoryId, out var factoryPointer);
        if (result < 0 || factoryPointer == IntPtr.Zero)
        {
            return DxgiAdapterEnumerationResult.Failure();
        }

        try
        {
            var factoryObject = Marshal.GetObjectForIUnknown(factoryPointer);
            try
            {
                if (factoryObject is not IDxgiFactory1 factory)
                {
                    return DxgiAdapterEnumerationResult.Failure();
                }

                return EnumerateFactory(factory);
            }
            finally
            {
                Marshal.ReleaseComObject(factoryObject);
            }
        }
        catch (COMException)
        {
            return DxgiAdapterEnumerationResult.Failure();
        }
        catch (InvalidCastException)
        {
            return DxgiAdapterEnumerationResult.Failure();
        }
        finally
        {
            Marshal.Release(factoryPointer);
        }
    }

    private static DxgiAdapterEnumerationResult EnumerateFactory(IDxgiFactory1 factory)
    {
        var adapters = new List<GpuAdapterDescriptor>();
        for (uint index = 0; ; index++)
        {
            var result = factory.EnumAdapters1(index, out var adapter);
            if (result == ErrorNotFound)
            {
                return DxgiAdapterEnumerationResult.Success(adapters);
            }

            if (result < 0)
            {
                return DxgiAdapterEnumerationResult.Failure();
            }

            try
            {
                var descriptor = TryReadAdapter(adapter);
                if (descriptor is null)
                {
                    return DxgiAdapterEnumerationResult.Failure();
                }

                adapters.Add(descriptor);
            }
            finally
            {
                Marshal.ReleaseComObject(adapter);
            }
        }
    }

    private static GpuAdapterDescriptor? TryReadAdapter(IDxgiAdapter1 adapter)
    {
        if (IntPtr.Size != 8 || Marshal.SizeOf<DxgiAdapterDesc1>() != ExpectedDescriptionSize)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal(ExpectedDescriptionSize);
        try
        {
            if (adapter.GetDesc1(buffer) < 0)
            {
                return null;
            }

            string label;
            unsafe
            {
                label = BoundedText.ReadNullTerminated(new ReadOnlySpan<char>((void*)buffer, 128));
            }

            var native = Marshal.PtrToStructure<DxgiAdapterDesc1>(buffer);
            return new GpuAdapterDescriptor(
                label,
                new GpuLuid(native.AdapterLuid.LowPart, native.AdapterLuid.HighPart),
                (ulong)native.DedicatedVideoMemory,
                (native.Flags & SoftwareAdapterFlag) != 0);
        }
        catch (ArgumentException)
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}

internal static partial class DxgiNative
{
    [LibraryImport("dxgi.dll")]
    internal static partial int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);
}
