using System.Runtime.InteropServices;

namespace TmLibrary;

public static class Platform
{
    public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    public static bool IsMacOS => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
    public static bool IsLinux => RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

    public static string ApplicationDirectory => AppDomain.CurrentDomain.BaseDirectory; 
}