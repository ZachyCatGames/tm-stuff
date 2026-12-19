namespace Test.Services;

public enum TaskType : ushort
{
    Invalid                 = 0x00,
    OpenFile                = 0x01,
    GetFileSize             = 0x02,
    SetFileSize             = 0x03,
    FileExists              = 0x05,
    ReadFile                = 0x06,
    WriteFile               = 0x07,
    FlushFile               = 0x08,
    SetPriorityForFile      = 0x09,
    GetPriorityForFile      = 0x0A,
    CloseFile               = 0x0B,
    CreateFile              = 0x0C,
    DeleteFile              = 0x0D,
    RenameFile              = 0x0E,
    GetIOType               = 0x0F,
    GetFileTimeStamp        = 0x2B,
    
    DirectoryExists         = 0x10,
    OpenDirectory           = 0x11,
    GetDirectoryEntryCount  = 0x12,
    ReadDirectory           = 0x13,
    CloseDirectory          = 0x14,
    SetPriorityForDirectory = 0x15,
    GetPriorityForDirectory = 0x16,
    CreateDirectory         = 0x17,
    DeleteDirectory         = 0x18,
    RenameDirectory         = 0x19,

    Socket                  = 0x1A,
    Close                   = 0x1B,
    Connect                 = 0x1C,
    Bind                    = 0x1D,
    Listen                  = 0x1E,
    Accept                  = 0x1F,
    Recv                    = 0x20,
    StartRecv               = 0x5D,
    Send                    = 0x21,
    SendProgressUpdate      = 0x5B,
    Shutdown                = 0x22,
    Fcntl                   = 0x23,
    Select                  = 0x60,
    
    ControllerRead          = 0x24,
    
    Debug                   = 0x26,
    WriteMiniCoreDump       = 0x41,
    FrozenThread            = 0x43,
    ReadDyingMessage        = 0x5E,
    
    BenchmarkReport         = 0x27,
    Benchmark               = 0x28,

    GetVar                  = 0x29,
    
    PmSuspend               = 0x2C,
    PmStateChange           = 0x56,
    
    AccessSettings          = 0x2D,
    
    DumpDiagnosticInfo      = 0x45,
}
