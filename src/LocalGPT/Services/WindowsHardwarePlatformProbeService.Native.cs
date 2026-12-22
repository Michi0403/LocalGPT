using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LocalGPT.WireProtocol;
using Microsoft.Win32;

namespace LocalGPT.Services;

/// <summary>Reads native Windows hardware details for capacity estimates.</summary>
public sealed partial class WindowsHardwarePlatformProbeService
{
    private readonly Guid factoryInterface = new("770aae78-f26f-4dba-a829-253c83d1b387");
    // The inherited COM methods occupy slots 0–11 on IDXGIFactory1 and 0–9 on IDXGIAdapter1.
    private const int EnumAdapters1Slot = 12;
    private const int GetDesc1Slot = 10;
    private const uint SoftwareAdapter = 2;

    [SupportedOSPlatform("windows")]
    private long? ReadNativePhysicalMemory()
    {
        try
        {
            if (!TryLoadSystemLibrary("kernel32.dll", out var library)) return null;
            try
            {
                var read = Marshal.GetDelegateForFunctionPointer<ReadMemoryStatus>(NativeLibrary.GetExport(library, "GlobalMemoryStatusEx"));
                var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
                return read(ref status) && status.TotalPhysical is > 0 and <= long.MaxValue
                    ? (long)status.TotalPhysical
                    : null;
            }
            finally
            {
                NativeLibrary.Free(library);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WindowsHardwarePlatformProbeService.ReadNativePhysicalMemory failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    private string ReadNativeCpuName()
    {
        try
        {
            return (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
            "ProcessorNameString", null) as string)?.Trim() ?? string.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WindowsHardwarePlatformProbeService.ReadNativeCpuName failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    private IReadOnlyList<OneWireHardwareDescriptor> ReadNativeGpus(CancellationToken cancellationToken)
    {
        try
        {
            if (!TryLoadSystemLibrary("dxgi.dll", out var library)) return [];
            try
            {
                var create = Marshal.GetDelegateForFunctionPointer<CreateFactory>(NativeLibrary.GetExport(library, "CreateDXGIFactory1"));
                return ReadNativeGpus(create, cancellationToken);
            }
            finally
            {
                NativeLibrary.Free(library);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WindowsHardwarePlatformProbeService.ReadNativeGpus failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    private IReadOnlyList<OneWireHardwareDescriptor> ReadNativeGpus(CreateFactory create, CancellationToken cancellationToken)
    {
        try
        {
            var result = new List<OneWireHardwareDescriptor>();
            if (create(in factoryInterface, out var factory) < 0 || factory == 0)
                return result;

            try
            {
                var enumerate = GetMethod<EnumAdapters1>(factory, EnumAdapters1Slot);
                for (var index = 0; index < 32; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (enumerate(factory, (uint)index, out var adapter) < 0 || adapter == 0)
                        break;

                    try
                    {
                        if (GetMethod<GetDesc1>(adapter, GetDesc1Slot)(adapter, out var description) < 0 ||
                            (description.Flags & SoftwareAdapter) != 0 ||
                            string.IsNullOrWhiteSpace(description.Name))
                            continue;

                        var dedicatedMemory = (ulong)description.DedicatedVideoMemory;
                        result.Add(new OneWireHardwareDescriptor
                        {
                            Kind = OneWireHardwareKind.Gpu,
                            Index = index,
                            Name = description.Name.Trim(),
                            Vendor = description.VendorId switch
                            {
                                0x1002 => "AMD",
                                0x10DE => "NVIDIA",
                                0x8086 => "Intel",
                                0x5143 => "Qualcomm",
                                _ => string.Empty
                            },
                            DedicatedMemoryBytes = dedicatedMemory is > 0 and <= long.MaxValue
                                ? (long)dedicatedMemory
                                : null,
                            IsOnline = true
                        });
                    }
                    finally
                    {
                        Marshal.Release(adapter);
                    }
                }
            }
            finally
            {
                Marshal.Release(factory);
            }
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WindowsHardwarePlatformProbeService.ReadNativeGpus failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private T GetMethod<T>(nint instance, int slot) where T : Delegate
    {
        try
        {
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WindowsHardwarePlatformProbeService.GetMethod failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool TryLoadSystemLibrary(string name, out nint library)
    {
        try
        {
            return NativeLibrary.TryLoad(name, typeof(WindowsHardwarePlatformProbeService).Assembly, DllImportSearchPath.System32, out library);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WindowsHardwarePlatformProbeService.TryLoadSystemLibrary failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool ReadMemoryStatus(ref MemoryStatus status);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int CreateFactory(in Guid interfaceId, out nint factory);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EnumAdapters1(nint factory, uint index, out nint adapter);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int GetDesc1(nint adapter, out AdapterDescription description);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Name;
        public uint VendorId;
        public uint DeviceId;
        public uint SubsystemId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public uint LuidLowPart;
        public int LuidHighPart;
        public uint Flags;
    }
}
