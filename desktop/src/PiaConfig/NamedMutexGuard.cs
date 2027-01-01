using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace PiaConfig;

/// <summary>
/// Windows named mutex with an explicit restrictive DACL
/// (SYSTEM and Administrators only). Wait/release run on a dedicated background thread so async
/// callers can hold the guard across awaits without violating Win32 mutex thread affinity.
/// </summary>
public sealed class NamedMutexGuard : IDisposable
{
    public const string OperationMutexName = @"Global\PiaConfigTunnelOperationMutex";
    public const string WatchdogMutexName = @"Global\PiaConfigTunnelWatchdogMutex";
    public const string LeaseMutexName = @"Global\PiaConfigLeaseMutex";
    public const string BackgroundTestMutexName = @"Global\PiaConfigBackgroundTestMutex";

    private const string MutexSddl = "D:(A;;GA;;;SY)(A;;GA;;;BA)";
    private const uint MutexAllAccess = 0x001F0001;
    private const uint WaitObject0 = 0x00000000;
    private const uint WaitAbandoned = 0x00000080;
    private const uint WaitTimeout = 0x00000102;
    private const uint Infinite = 0xFFFFFFFF;

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)]
        public bool InheritHandle;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string stringSecurityDescriptor, uint stringSDRevision, out IntPtr securityDescriptor, out uint securityDescriptorSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateMutexExW(ref SecurityAttributes mutexAttributes, string? name, uint flags, uint desiredAccess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReleaseMutex(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    private readonly ManualResetEventSlim _acquiredSignal = new(false);
    private readonly ManualResetEventSlim _releaseSignal = new(false);
    private readonly ManualResetEventSlim _exitedSignal = new(false);
    private bool _acquired;
    private bool _timedOut;
    private string? _error;
    private bool _disposed;

    private NamedMutexGuard(string name, int timeoutMs)
    {
        var thread = new Thread(() => HoldOnDedicatedThread(name, timeoutMs))
        {
            IsBackground = true,
            Name = "PiaConfigNamedMutex",
        };
        thread.Start();
        _acquiredSignal.Wait();
    }

    private void HoldOnDedicatedThread(string name, int timeoutMs)
    {
        IntPtr handle = IntPtr.Zero;
        IntPtr sd = IntPtr.Zero;
        try
        {
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(MutexSddl, 1, out sd, out _))
            {
                _error = "security descriptor: " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return;
            }
            var attrs = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = sd,
                InheritHandle = false,
            };
            handle = CreateMutexExW(ref attrs, name, 0, MutexAllAccess);
            if (handle == IntPtr.Zero)
            {
                _error = "create mutex: " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return;
            }
            uint wait = WaitForSingleObject(handle, timeoutMs < 0 ? Infinite : (uint)timeoutMs);
            if (wait == WaitObject0 || wait == WaitAbandoned)
            {
                _acquired = true;
            }
            else if (wait == WaitTimeout)
            {
                _timedOut = true;
            }
            else
            {
                _error = "wait mutex: " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
            }
        }
        catch (Exception ex)
        {
            _error = ex.GetType().Name + ": " + ex.Message;
        }
        finally
        {
            if (sd != IntPtr.Zero) LocalFree(sd);
            try { _acquiredSignal.Set(); } catch { }
            if (_acquired && handle != IntPtr.Zero)
            {
                _releaseSignal.Wait();
                ReleaseMutex(handle);
            }
            if (handle != IntPtr.Zero) CloseHandle(handle);
            try { _exitedSignal.Set(); } catch { }
        }
    }

    public static NamedMutexGuard? TryAcquire(string name, int timeoutMs, out bool timedOut, out string? error)
    {
        NamedMutexGuard guard;
        try
        {
            guard = new NamedMutexGuard(name, timeoutMs);
        }
        catch (Exception ex)
        {
            timedOut = false;
            error = ex.GetType().Name + ": " + ex.Message;
            return null;
        }
        timedOut = guard._timedOut;
        error = guard._error;
        if (guard._acquired) return guard;
        guard.Dispose();
        return null;
    }

    public static NamedMutexGuard? TryAcquire(string name, int timeoutMs)
    {
        return TryAcquire(name, timeoutMs, out _, out _);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _releaseSignal.Set(); } catch { }
        bool exited = false;
        try { exited = _exitedSignal.Wait(8000); } catch { }
        if (exited)
        {
            try { _acquiredSignal.Dispose(); } catch { }
            try { _releaseSignal.Dispose(); } catch { }
            try { _exitedSignal.Dispose(); } catch { }
        }
    }
}
