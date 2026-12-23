using System.Diagnostics;

namespace TmLibrary;

public class DebugUtil
{
    /* Via: https://stackoverflow.com/questions/361468/can-net-source-code-hard-code-a-debugging-breakpoint */
    [DebuggerHidden]
    [Conditional("DEBUG")]
    public static void DebugBreak()
    {
        if (Debugger.IsAttached)
            Debugger.Break();
    }
}