using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TmGui.Util;

public class AsyncLockHolder : IDisposable
{
    private readonly SemaphoreSlim sem;
        
    public AsyncLockHolder(SemaphoreSlim sem)
    {
        this.sem = sem;
    }

    public static AsyncLockHolder Enter(SemaphoreSlim sem)
    {
        sem.Wait();
        return new AsyncLockHolder(sem);
    }
    
    public static async Task<AsyncLockHolder> EnterAsync(SemaphoreSlim sem)
    {
        await sem.WaitAsync();
        return new AsyncLockHolder(sem);
    }

    public void Dispose() => this.sem.Release();
}
