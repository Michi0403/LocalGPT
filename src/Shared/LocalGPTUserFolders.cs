using System;
using System.IO;

namespace LocalGPT;

/// <summary>Shares the Linux user profile between the setup console and application before dependency injection is available.</summary>
internal static class LocalGPTUserFolders
{
    /// <summary>Resolves the installation base without requiring the Linux data directory to exist yet.</summary>
    /// <returns>The absolute XDG data home or its per-user default on Linux, and the original setup location elsewhere.</returns>
    internal static string ResolveLocalApplicationData()
    {
        try
        {
            if (!OperatingSystem.IsLinux())
                return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (!string.IsNullOrWhiteSpace(data))
            {
                if (!Path.IsPathFullyQualified(data))
                    throw new InvalidOperationException("XDG_DATA_HOME must be absolute. Check the launcher environment.");
                return Path.GetFullPath(data);
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
            if (!Path.IsPathFullyQualified(home))
                throw new InvalidOperationException("No absolute Linux home directory is available.");
            return Path.Combine(home, ".local", "share");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"LocalGPT could not resolve the user data location ({error.GetType().Name}).");
            throw;
        }
    }

    /// <summary>Prepares private Linux folders on first launch or setup. Existing permissions and contents are preserved.</summary>
    internal static void PrepareLinuxProfile()
    {
        try
        {
            if (!OperatingSystem.IsLinux())
                return;

            const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            var root = Path.Combine(ResolveLocalApplicationData(), "LocalGPT");
            Directory.CreateDirectory(root, owner);
            Directory.CreateDirectory(Path.Combine(root, "runtime"), owner);
            Directory.CreateDirectory(Path.Combine(root, "logs"), owner);
            Directory.CreateDirectory(Path.Combine(root, "LearningBase"), owner);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"LocalGPT could not prepare its user directories ({error.GetType().Name}).");
            throw;
        }
    }
}
