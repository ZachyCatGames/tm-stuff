namespace TmLibrary.nn;

public struct Result
{
    public const int  ModuleShift = 0;
    public const uint ModuleMask  = 0x1FF;
    public const int  DescriptionShift = 9;
    public const uint DescriptionMask  = 0xFFFFFE00;
    
    public uint Value { get; init; }
    
    public uint Module => (Value & ModuleMask) >> ModuleShift;
    public uint Description => (Value & DescriptionMask) >> DescriptionShift;

    public Result(uint result)
    {
        this.Value = result;
    }

    public Result(int module, int description)
    {
        this.Value = (((uint)module << ModuleShift) & ModuleMask) | 
                     (((uint)description << DescriptionShift) & DescriptionMask);
    }

    public bool Includes(Result other) => this.Value == other.Value;
}