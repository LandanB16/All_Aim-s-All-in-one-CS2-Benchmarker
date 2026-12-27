using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Cs2Benchmark.Core;
using static Cs2Benchmark.Engine.Native;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Listens to the real mouse and keyboard with Windows' Raw Input. Unlike a hook this only gets a copy, so it cannot delay the mouse. Its
/// thread sleeps until there is input. A key that a program presses has no device and is left out: BringToFront taps the Alt key itself.
/// </summary>
public sealed class RawInput : IDisposable
{
    const string ClassName = "Cs2BenchmarkInput";
    readonly byte[] data = new byte[256];
    readonly Thread thread; readonly ManualResetEvent ready = new(false); readonly WindowProcedure procedure;
    IntPtr window; Exception? problem; int oldX = int.MinValue, oldY;

    public InputCounter Counter { get; }
    /// <summary>Something happened that counts. Comes from the listening thread.</summary>
    public event Action<InputCounter>? Counted;

    static long Now => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;

    public RawInput(int forgiven = 1)
    {
        Counter = new InputCounter(Now, forgiven); procedure = Receive;
        thread = new Thread(Listen) { IsBackground = true, Name = "Mouse and keyboard" };
        thread.Start(); ready.WaitOne();
        if (problem != null) throw new InvalidOperationException("The mouse and keyboard could not be watched: " + problem.Message, problem);
    }

    void Listen()
    {
        const uint AlsoInBackground = 0x100, Remove = 1; IntPtr instance = GetModuleHandle(null);
        try
        {
            var definition = new WindowClass { Procedure = procedure, Instance = instance, Name = ClassName };
            if (RegisterClass(ref definition) == 0) throw new Win32Exception();
            window = CreateWindowEx(0, ClassName, "", 0, 0, 0, 0, 0, (IntPtr)(-3), IntPtr.Zero, instance, IntPtr.Zero); // a window that only gets messages
            if (window == IntPtr.Zero) throw new Win32Exception();
            Register(AlsoInBackground, window);
        }
        catch (Exception e) { problem = e; }
        ready.Set();
        if (problem == null)
        {
            while (GetMessage(out Message m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);
            try { Register(Remove, IntPtr.Zero); } catch (Win32Exception) { } // Windows also removes it when the window is gone
        }
        if (window != IntPtr.Zero) DestroyWindow(window);
        UnregisterClass(ClassName, instance);
    }

    static void Register(uint flags, IntPtr target)
    {
        const ushort Desktop = 1, Mouse = 2, Keyboard = 6;
        var d = new[] { new RawInputDevice { Page = Desktop, Usage = Mouse, Flags = flags, Target = target }, new RawInputDevice { Page = Desktop, Usage = Keyboard, Flags = flags, Target = target } };
        if (!RegisterRawInputDevices(d, 2, (uint)Marshal.SizeOf(typeof(RawInputDevice)))) throw new Win32Exception();
    }

    IntPtr Receive(IntPtr h, uint message, IntPtr w, IntPtr l)
    {
        const uint Input = 0xFF, CloseWindow = 0x10;
        if (message == Input && Read(l)) Counted?.Invoke(Counter);
        if (message == CloseWindow) { PostQuitMessage(0); return IntPtr.Zero; }
        return DefWindowProc(h, message, w, l);
    }

    /// <summary>Returns whether this input counts.</summary>
    bool Read(IntPtr input)
    {
        uint size = (uint)data.Length; int head = 8 + 2 * IntPtr.Size;
        uint got = GetRawInputData(input, 0x10000003, data, ref size, (uint)head);
        return got != uint.MaxValue && Interpret(data, (int)got, Now);
    }

    /// <summary>The bytes of a message of Windows: a header with the kind and the device, then the mouse or the key.</summary>
    internal bool Interpret(byte[] message, int length, long now)
    {
        int head = 8 + 2 * IntPtr.Size;
        if (length < head + 8) return false;
        if (BitConverter.ToInt64(message, 8) == 0 && BitConverter.ToUInt32(message, 0) == 1) return false; // a key pressed by a program. A click without a device can come from the touchpad of a laptop
        if (BitConverter.ToUInt32(message, 0) == 1)
        {
            bool down = (BitConverter.ToUInt16(message, head + 2) & 1) == 0, real = BitConverter.ToUInt16(message, head + 6) != 255;
            return down && real && Counter.Press(now);
        }
        const int Buttons = 0x01 | 0x04 | 0x10 | 0x40 | 0x100 | 0x400 | 0x800; // five buttons and both wheels
        if (length < head + 20) return false;
        if ((BitConverter.ToUInt16(message, head + 4) & Buttons) != 0) return Counter.Press(now);
        int x = BitConverter.ToInt32(message, head + 12), y = BitConverter.ToInt32(message, head + 16); long far;
        if ((BitConverter.ToUInt16(message, head) & 1) != 0) // tablets and remote control send places instead of distances
        {
            far = oldX == int.MinValue ? 0 : Math.Abs((long)x - oldX) + Math.Abs((long)y - oldY); oldX = x; oldY = y;
        }
        else far = Math.Abs((long)x) + Math.Abs((long)y);
        return far > 0 && Counter.Move(now, (int)Math.Min(far, 100000));
    }

    public void Dispose()
    {
        if (window != IntPtr.Zero) PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
        thread.Join(3000);
        ready.Dispose();
    }
}
