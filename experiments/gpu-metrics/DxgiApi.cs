using System.Runtime.InteropServices;

namespace GpuMetricsProbe;

[StructLayout(LayoutKind.Sequential)]
public struct LuidNative
{
    public uint LowPart;
    public int HighPart;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct DxgiAdapterDesc1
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

[StructLayout(LayoutKind.Sequential)]
public struct DxgiQueryVideoMemoryInfo
{
    public ulong Budget;
    public ulong CurrentUsage;
    public ulong AvailableForReservation;
    public ulong CurrentReservation;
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

[ComImport]
[Guid("645967a4-1392-4310-a798-8053ce3e93fd")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDxgiAdapter3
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

    [PreserveSig]
    int GetDesc2(IntPtr description);

    [PreserveSig]
    int RegisterHardwareContentProtectionTeardownStatusEvent(IntPtr eventHandle, out uint cookie);

    void UnregisterHardwareContentProtectionTeardownStatus(uint cookie);

    [PreserveSig]
    int QueryVideoMemoryInfo(
        uint nodeIndex,
        int memorySegmentGroup,
        out DxgiQueryVideoMemoryInfo information);

    [PreserveSig]
    int SetVideoMemoryReservation(uint nodeIndex, int memorySegmentGroup, ulong reservation);

    [PreserveSig]
    int RegisterVideoMemoryBudgetChangeNotificationEvent(IntPtr eventHandle, out uint cookie);

    void UnregisterVideoMemoryBudgetChangeNotification(uint cookie);
}

public static class DxgiApi
{
    private const int ErrorNotFound = unchecked((int)0x887A0002);
    private const int MemorySegmentGroupLocal = 0;
    private const int MemorySegmentGroupNonLocal = 1;

    public static IReadOnlyList<AdapterInfo> EnumerateAdapters()
    {
        var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        int result = DxgiNative.CreateDXGIFactory1(ref factoryId, out IntPtr factoryPointer);
        if (result < 0 || factoryPointer == IntPtr.Zero)
        {
            throw new InvalidOperationException($"CreateDXGIFactory1 failed with HRESULT 0x{result:X8}.");
        }

        object factoryObject = Marshal.GetObjectForIUnknown(factoryPointer);
        Marshal.Release(factoryPointer);
        try
        {
            var factory = (IDxgiFactory1)factoryObject;
            var adapters = new List<AdapterInfo>();
            for (uint index = 0; ; index++)
            {
                result = factory.EnumAdapters1(index, out IDxgiAdapter1 adapter);
                if (result == ErrorNotFound)
                {
                    break;
                }

                if (result < 0)
                {
                    throw new InvalidOperationException(
                        $"IDXGIFactory1.EnumAdapters1 failed with HRESULT 0x{result:X8}.");
                }

                try
                {
                    int descriptionSize = Marshal.SizeOf<DxgiAdapterDesc1>();
                    if (IntPtr.Size != 8 || descriptionSize != 312)
                    {
                        throw new PlatformNotSupportedException(
                            $"Unexpected DXGI_ADAPTER_DESC1 layout: process={IntPtr.Size * 8}-bit size={descriptionSize}.");
                    }

                    IntPtr descriptionBuffer = Marshal.AllocHGlobal(descriptionSize);
                    try
                    {
                        result = adapter.GetDesc1(descriptionBuffer);
                        if (result < 0)
                        {
                            throw new InvalidOperationException(
                                $"IDXGIAdapter1.GetDesc1 failed with HRESULT 0x{result:X8}.");
                        }

                        string label = Marshal.PtrToStringUni(descriptionBuffer) ?? string.Empty;
                        DxgiAdapterDesc1 description = Marshal.PtrToStructure<DxgiAdapterDesc1>(descriptionBuffer);

                        ulong localUsage = 0;
                        ulong nonLocalUsage = 0;
                        bool processMemoryAvailable = false;
                        if (adapter is IDxgiAdapter3 adapter3)
                        {
                            int localResult = adapter3.QueryVideoMemoryInfo(
                                nodeIndex: 0,
                                memorySegmentGroup: MemorySegmentGroupLocal,
                                out DxgiQueryVideoMemoryInfo local);
                            int nonLocalResult = adapter3.QueryVideoMemoryInfo(
                                nodeIndex: 0,
                                memorySegmentGroup: MemorySegmentGroupNonLocal,
                                out DxgiQueryVideoMemoryInfo nonLocal);
                            processMemoryAvailable = localResult >= 0 && nonLocalResult >= 0;
                            if (localResult >= 0)
                            {
                                localUsage = local.CurrentUsage;
                            }

                            if (nonLocalResult >= 0)
                            {
                                nonLocalUsage = nonLocal.CurrentUsage;
                            }
                        }

                        adapters.Add(new AdapterInfo(
                            checked((int)index),
                            label,
                            description.VendorId,
                            description.DeviceId,
                            description.Flags,
                            (ulong)description.DedicatedVideoMemory,
                            (ulong)description.DedicatedSystemMemory,
                            (ulong)description.SharedSystemMemory,
                            new Luid(description.AdapterLuid.LowPart, description.AdapterLuid.HighPart),
                            localUsage,
                            nonLocalUsage,
                            processMemoryAvailable));
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(descriptionBuffer);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(adapter);
                }
            }

            return adapters;
        }
        finally
        {
            Marshal.ReleaseComObject(factoryObject);
        }
    }

}

internal static partial class DxgiNative
{
    [LibraryImport("dxgi.dll")]
    internal static partial int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);
}
