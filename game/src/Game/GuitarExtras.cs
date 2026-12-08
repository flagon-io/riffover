using System;
using System.Runtime.InteropServices;
using System.Threading;
using Godot;

namespace Riffover.Game;

/// <summary>
/// The parts of an Xbox One/Series guitar that Windows.Gaming.Input leaves out: the tilt sensor
/// and the whammy bar. Windows only exposes those in the guitar's raw GIP input report, which
/// GameInput (GameInputRedist.dll) hands over. Measured on a PDP Riffmaster: byte 2 is tilt
/// (0 flat, about 240 neck up), byte 3 the whammy (0 or 255; this guitar sends no in-between), and bit 0 of
/// byte 14 the Share button, which Windows keeps out of Windows.Gaming.Input.
///
/// Other buttons still come from <see cref="XboxOneGuitars"/>; this only adds what that leaves out.
/// </summary>
public interface IGuitarExtras : IDisposable
{
    /// <summary>0 flat, 1 neck straight up.</summary>
    float Tilt { get; }

    /// <summary>0 released, 1 all the way down.</summary>
    float Whammy { get; }

    /// <summary>When Share was last pressed (monotonic seconds, as Time.GetTicksUsec), or 0: a second Surge button, as View is.</summary>
    double SharePressedAt { get; }

    bool Connected { get; }

    void Start();
}

public static class GuitarExtrasFactory
{
    /// <param name="isGuitar">Which devices (vendor, product) to read: the guitars found for buttons.</param>
    public static IGuitarExtras Create(Func<ushort, ushort, bool> isGuitar)
    {
#if WINDOWS
        if (Riffover.Platform.Capabilities.GuitarExtras)
        {
            return new GameInputGuitarExtras(isGuitar);
        }
#endif
        return new NullGuitarExtras();
    }
}

public sealed class NullGuitarExtras : IGuitarExtras
{
    public float Tilt => 0;
    public float Whammy => 0;
    public double SharePressedAt => 0;
    public bool Connected => false;
    public void Start() { }
    public void Dispose() { }
}

#if WINDOWS
/// <summary>
/// Polls GameInput's latest raw report from the guitar on its own thread. Called through the
/// COM vtables directly (GameInput v3 API, as in the Microsoft.GameInput 3.1 headers); the slot
/// numbers below follow the interface declarations in GameInput.h.
/// </summary>
public sealed unsafe class GameInputGuitarExtras : IGuitarExtras
{
    private const int KindRawDeviceReport = 0x1;
    private const int BackgroundInput = 0x40;

    // IGameInput
    private const int SlotGetCurrentReading = 4;
    private const int SlotSetFocusPolicy = 16;

    // IGameInputReading
    private const int SlotReadingGetDevice = 5;
    private const int SlotGetRawReport = 20;

    // IGameInputRawDeviceReport
    private const int SlotGetRawData = 6;

    // IGameInputDevice
    private const int SlotGetDeviceInfo = 3;

    private static readonly Guid IidGameInput = new("20EFC1C7-5D9A-43BA-B26F-B807FA48609C");

    private readonly Func<ushort, ushort, bool> _isGuitar;
    private Thread? _thread;
    private volatile bool _stop;
    private volatile float _tilt;
    private volatile float _whammy;
    private volatile bool _connected;
    private double _sharePressedAt;
    private bool _shareHeld;

    public GameInputGuitarExtras(Func<ushort, ushort, bool> isGuitar)
    {
        _isGuitar = isGuitar;
    }

    public float Tilt => _tilt;
    public float Whammy => _whammy;
    public double SharePressedAt => Volatile.Read(ref _sharePressedAt);
    public bool Connected => _connected;

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Guitar extras" };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(200);
    }

    private void Run()
    {
        void* gi;
        try
        {
            if (!NativeLibrary.TryLoad(System.IO.Path.Combine(System.Environment.SystemDirectory, "GameInputRedist.dll"), out var dll)
                && !NativeLibrary.TryLoad(System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles), "Microsoft GameInput", "x64", "GameInputRedist.dll"), out dll))
            {
                GD.Print("[guitars] GameInput not installed: no tilt or whammy");
                return;
            }

            if (!NativeLibrary.TryGetExport(dll, "GameInputInitialize", out var init))
            {
                GD.Print("[guitars] GameInput too old: no tilt or whammy");
                return;
            }

            var iid = IidGameInput;
            var hr = ((delegate* unmanaged[Stdcall]<Guid*, void**, int>)init)(&iid, &gi);
            if (hr < 0 || gi == null)
            {
                GD.Print($"[guitars] GameInput unavailable (0x{hr:X8}): no tilt or whammy");
                return;
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[guitars] GameInput failed: {ex.Message}");
            return;
        }

        var vt = *(void***)gi;
        ((delegate* unmanaged[Stdcall]<void*, int, void>)vt[SlotSetFocusPolicy])(gi, BackgroundInput);
        var getCurrent = (delegate* unmanaged[Stdcall]<void*, int, void*, void**, int>)vt[SlotGetCurrentReading];

        void* guitar = null; // the guitar's IGameInputDevice once found, so we read only its reports
        var buf = stackalloc byte[64];
        var lastSeen = DateTime.UtcNow;
        while (!_stop)
        {
            void* reading;
            if (getCurrent(gi, KindRawDeviceReport, guitar, &reading) >= 0 && reading != null)
            {
                var rv = *(void***)reading;
                if (guitar == null)
                {
                    void* dev;
                    ((delegate* unmanaged[Stdcall]<void*, void**, void>)rv[SlotReadingGetDevice])(reading, &dev);
                    if (dev != null)
                    {
                        if (IsGuitar(dev))
                        {
                            guitar = dev; // keep the reference
                            GD.Print("[guitars] reading tilt and whammy through GameInput");
                        }
                        else
                        {
                            Release(dev);
                        }
                    }
                }

                void* report = null;
                if (guitar != null && ((delegate* unmanaged[Stdcall]<void*, void**, byte>)rv[SlotGetRawReport])(reading, &report) != 0 && report != null)
                {
                    var size = ((delegate* unmanaged[Stdcall]<void*, nuint, void*, nuint>)(*(void***)report)[SlotGetRawData])(report, 64, buf);
                    if (size >= 4)
                    {
                        _tilt = Math.Clamp(buf[2] / 240f, 0f, 1f);
                        _whammy = buf[3] / 255f;
                        var share = size > 14 && (buf[14] & 1) != 0;
                        if (share && !_shareHeld)
                        {
                            Volatile.Write(ref _sharePressedAt, Time.GetTicksUsec() / 1_000_000.0);
                        }

                        _shareHeld = share;
                        _connected = true;
                        lastSeen = DateTime.UtcNow;
                    }

                    Release(report);
                }

                Release(reading);
            }
            else if (guitar != null && (DateTime.UtcNow - lastSeen).TotalSeconds > 5)
            {
                // Unplugged or switched off: look for it again.
                Release(guitar);
                guitar = null;
                _connected = false;
                _tilt = _whammy = 0;
            }

            Thread.Sleep(4);
        }
    }

    private bool IsGuitar(void* dev)
    {
        void* info;
        var dv = *(void***)dev;
        if (((delegate* unmanaged[Stdcall]<void*, void**, int>)dv[SlotGetDeviceInfo])(dev, &info) < 0 || info == null)
        {
            return false;
        }

        // GameInputDeviceInfo starts with vendorId, productId (uint16 each).
        return _isGuitar(*(ushort*)info, *((ushort*)info + 1));
    }

    private static void Release(void* unk) => ((delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)unk)[2])(unk);
}
#endif
