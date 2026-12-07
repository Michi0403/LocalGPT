using System.Diagnostics;
using System.Runtime.InteropServices;
using LocalGPT.Hyperlight;

var root = Path.GetFullPath(args[0]);
var rid = RuntimeInformation.RuntimeIdentifier;
var launcherName = OperatingSystem.IsWindows() ? "hluk.exe" : "hluk";
var store = Path.Combine(root, "packages");
var bundle = new HyperlightRuntimeBundle(Path.Combine(root, "empty-app"), store, launcherName);
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
if (args[1] == "restore")
{
    Require(!bundle.TryVerifyAll(timeout.Token), "Fresh profile initially has no bundle");
    using var client = new HttpClient();
    await bundle.RestoreAsync(client, null, timeout.Token);
}
else
{
    using var client = new HttpClient(new DenyHttp());
    await bundle.RestoreAsync(client, null, timeout.Token);
}

Require(bundle.TryVerifyAll(timeout.Token), "All eight guests, launcher and WABT verified for " + rid);
Require(File.Exists(bundle.ResolveCompiler()), "WABT resolves from the restored bundle");
var launch = bundle.ResolveGuest("python", null);
var expectedLauncher = Path.Combine(store, "0.19.1", rid, "bin", launcherName);
Require(Path.GetFullPath(launch.Executable) == expectedLauncher, "Python resolved the managed launcher for " + rid);
if (OperatingSystem.IsMacOS())
{
    var verify = new ProcessStartInfo("/usr/bin/codesign") { UseShellExecute = false };
    foreach (var argument in new[] { "--verify", "--strict", launch.Executable })
        verify.ArgumentList.Add(argument);
    using var codesign = Process.Start(verify) ?? throw new Exception("codesign did not start");
    await codesign.WaitForExitAsync(timeout.Token);
    Require(codesign.ExitCode == 0, "The restored macOS launcher signature is valid");
}
if (args[1] == "boot")
{
    if (new HyperlightHost().GetBlocker() is { } blocker)
    {
        using var device = File.OpenHandle("/dev/kvm", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        var api = DiagnosticNative.Ioctl(device.DangerousGetHandle().ToInt32(), 0xAE00, IntPtr.Zero);
        throw new InvalidOperationException($"{blocker} ioctl returned {api}, errno {Marshal.GetLastPInvokeError()}.");
    }
    Console.WriteLine("Codex testing. The runner account passes LocalGPT's KVM probe.");
    var script = Path.Combine(root, "codex-hyperlight-smoke.py");
    await File.WriteAllTextAsync(script, "print('LocalGPT Hyperlight OK')", timeout.Token);
    var start = new ProcessStartInfo(launch.Executable) { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (var argument in new[] { "run", "--initrd", launch.GuestImage, "--scratch-mb", "256", script })
        start.ArgumentList.Add(argument);
    using var guest = Process.Start(start) ?? throw new Exception("Python guest did not start");
    var output = guest.StandardOutput.ReadToEndAsync(timeout.Token);
    await guest.WaitForExitAsync(timeout.Token);
    Require(guest.ExitCode == 0 && (await output).Trim() == "LocalGPT Hyperlight OK", "Recovered Python guest produced exact output");
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    Console.WriteLine("Codex testing. " + message);
}

sealed class DenyHttp : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        => throw new InvalidOperationException("A healthy restarted profile tried to download another package.");
}

static class DiagnosticNative
{
    [DllImport("libc", EntryPoint = "ioctl", ExactSpelling = true, SetLastError = true)]
    internal static extern int Ioctl(int fileDescriptor, nuint request, IntPtr argument);
}
