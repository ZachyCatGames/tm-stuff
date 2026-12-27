using System;

namespace TmGui.Services.Rpc;

public class ManagerContextFlags
{
    public const UInt64 TargetEvent    = (1 << 0);
    public const UInt64 TargetDiscover = (1 << 1);
}