using System;
using System.IO;
using System.Runtime.InteropServices;

namespace LocalGPT.Hyperlight;

/// <summary>Checks the host hypervisor from the same account that launches LocalGPT guests.</summary>
public sealed class HyperlightHost
{
    internal string? GetBlocker()
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsHypervisorAvailable() ? null :
                "Windows Hypervisor Platform is unavailable. Enable Windows Hypervisor Platform in Windows Features or run LocalGPT Setup with --enable-hyperlight. Restart if prompted and enable CPU virtualization in UEFI if needed.";
        }

        if (OperatingSystem.IsLinux())
        {
            try
            {
                using var kvm = File.OpenHandle("/dev/kvm", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                // The Linux KVM driver requires a zero argument for KVM_GET_API_VERSION.
                if (Ioctl(kvm.DangerousGetHandle().ToInt32(), 0xAE00, IntPtr.Zero) == 12)
                    return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            return "The LocalGPT account cannot use /dev/kvm. Enable CPU virtualization, load the KVM module, and grant this account access to /dev/kvm (often through the kvm group). Sign in again or restart the service after changing group membership.";
        }

        if (OperatingSystem.IsMacOS())
        {
            nuint size = sizeof(int);
            if (SysctlByName("kern.hv_support", out var supported, ref size, IntPtr.Zero, 0) == 0 && supported == 1)
                return null;
            return "Apple Hypervisor.framework is unavailable. Run LocalGPT on supported Apple silicon with virtualization available to this system.";
        }

        return "This host has no supported Hyperlight hypervisor.";
    }

    private bool WindowsHypervisorAvailable()
    {
        try
        {
            // WHvCapabilityCodeHypervisorPresent returns a four-byte BOOL.
            return WindowsHypervisorCapability(0, out var present, sizeof(int), out var written) == 0 &&
                written == sizeof(int) && present != 0;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    [DllImport("WinHvPlatform.dll", EntryPoint = "WHvGetCapability", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WindowsHypervisorCapability(int code, out int capability, uint size, out uint written);

    [DllImport("libc", EntryPoint = "ioctl", ExactSpelling = true)]
    private static extern int Ioctl(int fileDescriptor, nuint request, IntPtr argument);

    [DllImport("libSystem.B.dylib", EntryPoint = "sysctlbyname", ExactSpelling = true)]
    private static extern int SysctlByName(string name, out int previous, ref nuint previousSize, IntPtr next, nuint nextSize);
}
