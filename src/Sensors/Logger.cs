using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace Cs2Benchmark.Sensors;

/// <summary>Reads all sensors at fixed times and writes them in the format of HWiNFO64's log, so that the app and other programs for these logs can read them.</summary>
sealed class Logger : IDisposable
{
    const int Slow = 4; // drives, memory modules and network change slowly or cost much, so they are only read every fourth time
    readonly Computer computer; readonly CoreCounters counters; readonly SmuTable? smu; readonly NvidiaExtra nvidia = new(); readonly HardwareErrors errors = new(); readonly List<IHardware> fast = new(), slow = new(); readonly List<Column> columns = new(); int round;

    public IReadOnlyList<Column> Columns => columns;
    public int Lines { get; private set; }
    /// <summary>Times at which the last reading was not finished yet.</summary>
    public int Missed { get; private set; }

    public Logger()
    {
        if (!LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled) Warning = "The driver PawnIO is not installed, so clocks, temperatures and power of the CPU and the board are missing. LibreHardwareMonitor installs it: https://pawnio.eu";
        computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsMotherboardEnabled = true, IsStorageEnabled = true, IsNetworkEnabled = true }; computer.Open();
        foreach (IHardware h in computer.Hardware) (h.HardwareType is HardwareType.Storage or HardwareType.Network || h.HardwareType == HardwareType.Memory && h.Sensors.Any(s => s.SensorType is SensorType.Temperature or SensorType.Timing) ? slow : fast).Add(h);
        string cpu = computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu)?.Name ?? ""; counters = new CoreCounters(cpu.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0, cpu.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0);
        if (cpu.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0) { smu = new SmuTable(); if (!smu.IsKnown) { smu.Dispose(); smu = null; } }
        for (int i = 0; i < 2; i++) { Update(); Thread.Sleep(100); } round = 0; // many sensors only exist or have a value after the second reading
        foreach (IHardware h in fast.OrderBy(h => h.HardwareType switch { HardwareType.Memory => 0, HardwareType.Cpu => 1, HardwareType.Motherboard => 2, _ => 3 }).Concat(slow)) if (h.HardwareType == HardwareType.Memory && !slow.Contains(h)) AddMemory(h); else Add(h, h);
        columns.Add(new Column("Total Errors", "", "Windows Hardware Errors (WHEA)", () => errors.Count, "0"));
    }

    public string Warning { get; } = "";

    /// <summary>Only writes these columns and looks for no hardware. This is for the tests.</summary>
    internal Logger(IEnumerable<Column> made) { computer = new Computer(); counters = new CoreCounters(false, false); columns.AddRange(made); }

    /// <summary>LibreHardwareMonitor gives the memory in GB, HWiNFO64 in MB.</summary>
    void AddMemory(IHardware h)
    {
        bool isVirtual = h.Name.StartsWith("Virtual", StringComparison.Ordinal); string kind = isVirtual ? "Virtual" : "Physical";
        foreach (ISensor s in h.Sensors) { ISensor sensor = s; if (s.SensorType == SensorType.Load) columns.Add(new Column($"{kind} Memory Load", "%", "System", () => sensor.Value ?? double.NaN)); else if (s.SensorType == SensorType.Data) columns.Add(new Column($"{kind} Memory {(s.Name.EndsWith("Used", StringComparison.Ordinal) ? isVirtual ? "Committed" : "Used" : "Available")}", "MB", "System", () => sensor.Value is float v ? 1024.0 * v : double.NaN)); }
    }

    void Add(IHardware h, IHardware top)
    {
        string device = h == top ? h.HardwareType switch { HardwareType.Cpu => $"CPU [#0]: {h.Name}", HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => $"GPU: {h.Name}", HardwareType.Memory => $"System: {h.Name}", _ => h.Name } : $"{top.Name} ({h.Name})";
        foreach (ISensor s in h.Sensors.OrderBy(s => s.SensorType).ThenBy(s => s.Index))
        {
            if (s.SensorType == SensorType.Timing || s.Name.Contains("Limit") && top.HardwareType == HardwareType.Memory || s.Name is "Temperature Sensor Resolution" or "Capacity") continue; // they never change
            if (h.HardwareType == HardwareType.Cpu && counters.Threads.Count > 0 && s.Name.EndsWith("(Effective)", StringComparison.Ordinal)) continue; // read below, for each thread
            ISensor sensor = s; double scale = s.SensorType == SensorType.Throughput ? h.HardwareType == HardwareType.Network ? 1 / 1024.0 : 1 / 1048576.0 : s.SensorType == SensorType.Data && h.HardwareType == HardwareType.Network ? 1024 : 1; string name = Names.Of(h.HardwareType, s.SensorType, s.Name), unit = h.HardwareType == HardwareType.Network && s.SensorType == SensorType.Throughput ? "KB/s" : h.HardwareType == HardwareType.Network && s.SensorType == SensorType.Data ? "MB" : Names.Unit(s.SensorType);
            if (smu != null && h.HardwareType == HardwareType.Cpu && s.SensorType == SensorType.Clock && (name == "Core Clocks (avg)" || name.StartsWith("Core ", StringComparison.Ordinal) && name.EndsWith(" Clock", StringComparison.Ordinal))) name = "Momentary " + name; // the ones of the power controller are smoothed and come below
            if (smu != null && h.HardwareType == HardwareType.Cpu && (s.SensorType == SensorType.Factor || s.SensorType == SensorType.Voltage && name.EndsWith(" VID", StringComparison.Ordinal))) continue; // LibreHardwareMonitor 0.9.6 reads both wrongly on this CPU: 0.38 V under load, and a ratio that never changes
            if (top.HardwareType == HardwareType.Motherboard && Names.OnBoard(top.Name, s.SensorType, s.Index) is var (known, factor)) { name = known; scale = factor; }
            columns.Add(new Column(name, unit, device, () => sensor.Value is float v ? v * scale : double.NaN, s.SensorType is SensorType.Voltage or SensorType.Data or SensorType.Throughput or SensorType.Power ? "0.000" : "0.0"));
        }
        if (h.HardwareType == HardwareType.Cpu)
        {
            counters.UseNames(h.Sensors.Where(s => s.SensorType == SensorType.Clock).OrderBy(s => s.Index).Select(s => Names.Of(h.HardwareType, s.SensorType, s.Name)).Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, @"^([PE]-c|C)ore \d+ Clock\z")).Select(n => n.Substring(0, n.Length - 6)).ToList());
            foreach (CoreCounters.Counter c in counters.Threads) { columns.Add(new Column($"{c.Name} Effective Clock", "MHz", device, () => c.Effective)); columns.Add(new Column($"{c.Name} C0 Residency", "%", device, () => c.Awake)); }
            if (counters.Threads.Count > 0) { columns.Add(new Column("Core Effective Clocks (avg)", "MHz", device, () => counters.Threads.Average(c => c.Effective))); columns.Add(new Column("Core C0 Residency (avg)", "%", device, () => counters.Threads.Average(c => c.Awake))); }
            if (smu != null) foreach (var (name, unit, value, format) in smu.Columns()) columns.Add(new Column(name, unit, device, value, format));
        }
        if (h.HardwareType == HardwareType.GpuNvidia && !columns.Any(c => c.Name == "GPU Video Clock")) foreach (var (name, unit, value, format) in nvidia.Columns()) columns.Add(new Column(name, unit, device, value, format));
        foreach (IHardware below in h.SubHardware) Add(below, top);
    }

    void Update()
    {
        static void Read(IHardware h) { h.Update(); foreach (IHardware below in h.SubHardware) Read(below); }
        counters.Update(); smu?.Update(); nvidia.Update(); foreach (IHardware h in fast) Read(h); if (round++ % Slow == 0) foreach (IHardware h in slow) Read(h);
    }

    static string Quote(string text) => $"\"{text.Replace("\"", "'")}\"";

    /// <summary>Logs until it is told to stop. The times are counted from the start, so an interval that took longer does not move the ones after it.</summary>
    public void Write(string file, int interval, WaitHandle stop, Action? begun = null, Action? line = null)
    {
        Encoding ansi = Encoding.GetEncoding(1252); // HWiNFO64 writes its logs in this one
        using var w = new StreamWriter(new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete), ansi);
        w.WriteLine("Date,Time," + string.Concat(columns.Select(c => Quote(c.Head) + ","))); w.Flush(); Update(); var clock = Stopwatch.StartNew(); long next = interval; begun?.Invoke(); var text = new StringBuilder();
        while (!stop.WaitOne((int)Math.Max(0, next - clock.ElapsedMilliseconds)))
        {
            DateTime now = DateTime.Now; Update(); text.Clear(); text.Append(now.ToString("d.M.yyyy,H:mm:ss.fff,", CultureInfo.InvariantCulture)); foreach (Column c in columns) text.Append(c.Cell()).Append(',');
            w.WriteLine(text.ToString()); w.Flush(); Lines++; line?.Invoke(); next += interval; while (next <= clock.ElapsedMilliseconds) { next += interval; Missed++; }
        }
        w.WriteLine("Date,Time," + string.Concat(columns.Select(c => Quote(c.Head) + ","))); w.WriteLine(",," + string.Concat(columns.Select(c => Quote(c.Device) + ",")));
    }

    public void Dispose() { counters.Dispose(); smu?.Dispose(); nvidia.Dispose(); errors.Dispose(); computer.Close(); }
}
