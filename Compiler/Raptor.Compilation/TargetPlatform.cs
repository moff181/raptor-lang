using System.Runtime.InteropServices;

namespace Raptor.Compilation;

// Has to match Internals
public enum OperatingSystemKind
{
    Windows = 0,
    Linux = 1,
}

public record TargetPlatform(
    OperatingSystemKind OperatingSystem,
    string Triple,
    string ObjectExtension,
    string StaticLibraryExtension,
    string ExecutableExtension)
{
    public string ObjectFileName(string name) => $"{name}{ObjectExtension}";

    public string StaticLibraryFileName(string name) => $"{name}{StaticLibraryExtension}";

    public string ExecutableFileName(string name) => $"{name}{ExecutableExtension}";

    public static TargetPlatform DetectHost()
    {
        string arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x86_64",
            Architecture.Arm64 => "aarch64",
            var other => throw new PlatformNotSupportedException($"The {other} architecture is not supported."),
        };

        if (System.OperatingSystem.IsWindows())
        {
            return new TargetPlatform(OperatingSystemKind.Windows, $"{arch}-pc-windows-msvc", ".obj", ".lib", ".exe");
        }

        if (System.OperatingSystem.IsLinux())
        {
            return new TargetPlatform(OperatingSystemKind.Linux, $"{arch}-unknown-linux-gnu", ".o", ".a", string.Empty);
        }

        throw new PlatformNotSupportedException(
            $"Raptor does not support {RuntimeInformation.OSDescription}. Only Windows and Linux are supported.");
    }
}
