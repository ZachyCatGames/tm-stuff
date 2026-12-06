using System.Text.RegularExpressions;

namespace TmLibrary;

public class PathConversion
{
    private static readonly Regex driveRegex = new Regex("^/[aA-zZ]:/");
    private static readonly Regex driveRegex2 = new Regex("^[aA-zZ]:/");
    
    private static bool IsUnix => Environment.OSVersion.Platform == PlatformID.Unix || Environment.OSVersion.Platform == PlatformID.MacOSX;
    
    public static string HioToHost(string path)
    {
        /*
         * On *nix, pretend that all drives point at root.
         * I might try doing some drive emulation bs at some point
         * since *nix and win have diff directory structures. But idk.
         */
        if (IsUnix)
        {
            /* Linux doesn't like backslashes in paths (based). */
            path = path.Replace('\\', '/');
            
            if (driveRegex.IsMatch(path))
            {
                return path.Substring(3);
            }
            if (driveRegex2.IsMatch(path))
            {
                return path.Substring(2);
            }
        }

        return path;
    }

    public static string HostToHio(string path)
    {
        /* On *nix, pretend that root corresponds to c:/ */
        if (IsUnix && path.Length > 0 && path[0] == '/')
            return "c:" + path;

        return path;
    }
}