using System.Runtime.InteropServices;

namespace Riffover.Platform;

/// <summary>
/// Linux: gives .NET back the two signals it runs on. A null reference or a division by zero in C# arrives as SIGSEGV or
/// SIGFPE, which .NET's handler turns into an ordinary exception. Sentry's crash handler puts itself in front, so every one of
/// them, even caught, was reported as the engine crashing, and the real crash after it wasn't reported at all. Sentry's native
/// SDK can let .NET go first (SENTRY_HANDLER_STRATEGY_CHAIN_AT_START), but its SDK for Godot doesn't offer it (2.6.1); use
/// that instead once it does. The price: a segmentation fault inside the engine itself isn't reported on Linux. Its other
/// crashes are (SIGILL, SIGABRT, SIGBUS…). Windows has its own way to tell the two apart, and needs none of this.
/// </summary>
internal readonly struct RuntimeSignals
{
    private const int SigFpe = 8;
    private const int SigSegv = 11;

    private readonly byte[]? _fpe;
    private readonly byte[]? _segv;

    private RuntimeSignals(byte[]? fpe, byte[]? segv)
    {
        _fpe = fpe;
        _segv = segv;
    }

    /// <summary>The handlers as they are now, before Sentry starts.</summary>
    public static RuntimeSignals Save() => System.OperatingSystem.IsLinux() ? new(Read(SigFpe), Read(SigSegv)) : default;

    /// <summary>Puts them back, once Sentry has started.</summary>
    public void Restore()
    {
        if (_fpe != null)
        {
            _ = sigaction(SigFpe, _fpe, null);
        }

        if (_segv != null)
        {
            _ = sigaction(SigSegv, _segv, null);
        }
    }

    private static byte[]? Read(int signal)
    {
        var action = new byte[256]; // struct sigaction is 152 bytes on x86_64; only ever handed back as it came
        return sigaction(signal, null, action) == 0 ? action : null;
    }

    [DllImport("libc")]
    private static extern int sigaction(int signum, byte[]? act, byte[]? oldact);
}
