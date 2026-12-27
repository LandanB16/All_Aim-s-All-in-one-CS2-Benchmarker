using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Cs2Benchmark.Sensors;

/// <summary>What NVIDIA's own library (NVML, a part of its driver) says about the card, when there is only one, and LibreHardwareMonitor does not show: more clocks, the power limit, what holds the card back, and its PCIe link.</summary>
sealed class NvidiaExtra : IDisposable
{
    const uint Shader = 1, Video = 3; const ulong PowerCap = 0x4, Sync = 0x10, PowerBrake = 0x80, Hot = 0x20 | 0x40;
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr device, uint type, out uint mhz);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr device, out uint milliwatts);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong reasons);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr device, out uint generation);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPcieReplayCounter(IntPtr device, out uint count);

    readonly IntPtr card; readonly bool started; ulong reasons; bool known;
    public bool Works => card != IntPtr.Zero;

    public NvidiaExtra()
    {
        try { started = nvmlInit_v2() == 0; if (started && nvmlDeviceGetCount_v2(out uint count) == 0 && count == 1 /* with more, nothing says which one is meant */ && nvmlDeviceGetHandleByIndex_v2(0, out IntPtr first) == 0) card = first; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { } // no NVIDIA card
    }

    public void Update() { if (Works) known = nvmlDeviceGetCurrentClocksThrottleReasons(card, out reasons) == 0; }

    /// <summary>HWiNFO64 writes Yes and No for these, and the app shows them as a share of the time.</summary>
    double Is(ulong reason) => !known ? double.NaN : (reasons & reason) != 0 ? 1 : 0;

    public IEnumerable<(string Name, string Unit, Func<double> Value, string Format)> Columns()
    {
        if (!Works) yield break;
        yield return ("GPU Video Clock", "MHz", () => nvmlDeviceGetClockInfo(card, Video, out uint v) == 0 ? v : double.NaN, "0.0"); yield return ("GPU Shader Clock", "MHz", () => nvmlDeviceGetClockInfo(card, Shader, out uint v) == 0 ? v : double.NaN, "0.0");
        yield return ("GPU Power Limit", "W", () => nvmlDeviceGetEnforcedPowerLimit(card, out uint v) == 0 ? v / 1000.0 : double.NaN, "0.0"); yield return ("PCIe Link Speed", "GT/s", () => nvmlDeviceGetCurrPcieLinkGeneration(card, out uint g) == 0 && g is > 0 and < 7 ? new[] { 2.5, 5, 8, 16, 32, 64 }[g - 1] : double.NaN, "0.0");
        yield return ("Replay Count", "", () => nvmlDeviceGetPcieReplayCounter(card, out uint v) == 0 ? v : double.NaN, "0"); yield return ("Performance Limit - Power", "Yes/No", () => Is(PowerCap | PowerBrake), "yes"); yield return ("Performance Limit - Thermal", "Yes/No", () => Is(Hot), "yes"); yield return ("Performance Limit - SLI GPUBoost Sync", "Yes/No", () => Is(Sync), "yes");
    }

    public void Dispose() { if (started) nvmlShutdown(); }
}
