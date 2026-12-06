namespace TmLibrary.nn;

public struct Result
{
    public const int  ModuleShift = 0;
    public const uint ModuleMask  = 0x1FF;
    public const int  DescriptionShift = 9;
    public const uint DescriptionMask  = 0xFFFFFE00;

    private uint _value;
    
    public uint Value => _value;
    public uint Module => (Value & ModuleMask) >> ModuleShift;
    public uint Description => (Value & DescriptionMask) >> DescriptionShift;

    public Result(uint result)
    {
        this._value = result;
    }

    public Result(int module, int description)
    {
        this._value = (((uint)module << ModuleShift) & ModuleMask) | 
                      (((uint)description << DescriptionShift) & DescriptionMask);
    }

    public bool Includes(Result other) => this.Value == other.Value;


    public const uint SuccessValue = 0;
    
    public static Result Success() => new Result(SuccessValue);
}