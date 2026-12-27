using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.PawnIo;

namespace Cs2Benchmark.Sensors;

/// <summary>
/// The table in which the power controller of a Ryzen keeps what it measures. LibreHardwareMonitor can fetch it, but knows only what is in a few versions of it. The places below were
/// found by comparing the values of the table with known loads and with a log of HWiNFO64 from the same seconds (docs/parity/sensors.md). They are only used for exactly this version.
/// </summary>
sealed class SmuTable : IDisposable
{
    const uint GraniteRidge = 0x620105; const int Values = 460, Places = 8, Temperatures = 317;
    readonly RyzenSmu smu; float[] now = new float[Values], before = new float[Values]; bool works; readonly int[] cores = Array.Empty<int>();

    public bool IsKnown { get; }

    /// <param name="count">How many cores Windows sees. A Ryzen with 6 cores has the same table with 8 places, and two of them stay empty.</param>
    public SmuTable(int count)
    {
        smu = new RyzenSmu();
        try { smu.ResolvePmTable(out uint version, out _); IsKnown = version == GraniteRidge; if (IsKnown) { Update(); cores = Enumerable.Range(0, Places).Where(i => now[Temperatures + i] > 0).ToArray(); IsKnown = works && cores.Length == count && this[325 + cores[0]] is > 0.3 and < 8; } }
        catch (Exception e) when (e is System.IO.IOException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or TimeoutException) { IsKnown = false; } // another CPU, or another program does not let go of the controller
    }

    double this[int place] => works ? now[place] : double.NaN;

    public void Update()
    {
        // LibreHardwareMonitor does not say when the controller was too busy: then the table is the one from before, or full of zeros. Two real ones are never the same in every value
        try { smu.UpdatePmTable(); long[] all = smu.ReadPmTable(Values / 2); works = all.Length >= Values / 2; if (works) { (now, before) = (before, now); Buffer.BlockCopy(all, 0, now, 0, 4 * Values); works = !now.SequenceEqual(before) && now.Any(v => v != 0); } }
        catch (Exception e) when (e is System.IO.IOException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or TimeoutException) { works = false; } // empty cells for this line
    }

    public IEnumerable<(string Name, string Unit, Func<double> Value, string Format)> Columns()
    {
        for (int i = 0; i < cores.Length; i++)
        {
            // It also has the effective clock (333) and the time awake (341), but only of the last moment. The CPU counts both over the whole time between two lines, see CoreCounters
            int c = i, at = cores[i]; yield return ($"Core {c} Clock", "MHz", () => 1000 * this[325 + at], "0.0"); yield return ($"Core {c} VID", "V", () => this[309 + at], "0.000");
            yield return ($"Core {c} C1 Residency", "%", () => this[349 + at], "0.0"); yield return ($"Core {c} C6 Residency", "%", () => this[357 + at], "0.0"); yield return ($"Core{c} (CCD1)", "°C", () => this[Temperatures + at], "0.0");
        }
        double Average(int from) => cores.Average(i => this[from + i]);
        yield return ("Core Clocks (avg)", "MHz", () => 1000 * Average(325), "0.0"); yield return ("Core VIDs (avg)", "V", () => Average(309), "0.000");
        yield return ("Core C1 Residency (avg)", "%", () => Average(349), "0.0"); yield return ("Core C6 Residency (avg)", "%", () => Average(357), "0.0"); yield return ("Core Temperatures (avg)", "°C", () => Average(317), "0.0");
        yield return ("L3 Cache (CCD1)", "°C", () => this[448], "0.0"); yield return ("CPU IOD Hotspot", "°C", () => this[278], "0.0"); yield return ("CPU VDDCR_VDD VRM (SVI3 TFN)", "°C", () => this[52], "0.0"); yield return ("CPU VDDCR_SOC VRM (SVI3 TFN)", "°C", () => this[57], "0.0"); yield return ("CPU VDD_MISC VRM (SVI3 TFN)", "°C", () => this[62], "0.0");
        yield return ("CPU VDDCR_SOC Voltage (SVI3 TFN)", "V", () => this[54], "0.000"); yield return ("CPU VDD_MISC Voltage (SVI3 TFN)", "V", () => this[58], "0.000"); yield return ("CPU VDDCR_VDD Voltage (SVI3 TFN)", "V", () => this[49], "0.000");
        yield return ("CPU Core Current (SVI3 TFN)", "A", () => this[50], "0.000"); yield return ("SoC Current (SVI3 TFN)", "A", () => this[55], "0.000"); yield return ("MISC Current (SVI3 TFN)", "A", () => this[60], "0.000");
        yield return ("CPU Core Power (SVI3 TFN)", "W", () => this[51], "0.000"); yield return ("CPU SoC Power (SVI3 TFN)", "W", () => this[56], "0.000"); yield return ("CPU PPT", "W", () => this[3], "0.000"); yield return ("CPU PPT Limit", "%", () => this[2] > 0 ? 100 * this[3] / this[2] : double.NaN, "0.0");
        yield return ("Core+SoC+MISC Power (SVI3 TFN)", "W", () => this[51] + this[56] + this[61], "0.000"); yield return ("CPU EDC", "A", () => this[64], "0.000"); yield return ("CPU EDC Limit", "%", () => this[63] > 0 ? 100 * this[64] / this[63] : double.NaN, "0.0");
        yield return ("CPU TDC", "A", () => this[9], "0.000"); yield return ("CPU TDC Limit", "%", () => this[8] > 0 ? 100 * this[9] / this[8] : double.NaN, "0.0"); yield return ("Frequency Limit - Global", "MHz", () => 1000 * this[27], "0.0");
        yield return ("Infinity Fabric Clock (FCLK)", "MHz", () => this[71], "0.0"); yield return ("Memory Controller Clock (UCLK)", "MHz", () => this[75], "0.0");
    }

    public void Dispose() => smu.Close();
}
