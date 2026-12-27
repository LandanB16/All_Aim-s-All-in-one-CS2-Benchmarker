using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace Cs2Benchmark.Sensors;

/// <summary>One column of the log: its name with the unit, the device it belongs to, and where its value comes from. NaN is an empty cell.</summary>
sealed record Column(string Name, string Unit, string Device, Func<double> Value, string Format = "0.0")
{
    public string Head => $"{Name} [{Unit}]";
    public string Cell() { double v = Value(); return double.IsNaN(v) || double.IsInfinity(v) ? "" : Format == "yes" ? v > 0 ? "Yes" : "No" : v.ToString(Format, CultureInfo.InvariantCulture); }
}

/// <summary>
/// Gives the sensors of LibreHardwareMonitor the names that HWiNFO64 uses, because the app and the older logs know these. A sensor without such a name keeps its own. HWiNFO64 counts cores
/// from 0, LibreHardwareMonitor from 1.
/// </summary>
static class Names
{
    static readonly Dictionary<(HardwareType, SensorType, string), string> Known = new()
    {
        [(HardwareType.Cpu, SensorType.Clock, "Bus Speed")] = "Bus Clock",
        [(HardwareType.Cpu, SensorType.Clock, "Cores (Average)")] = "Core Clocks (avg)", [(HardwareType.Cpu, SensorType.Clock, "Cores (Average Effective)")] = "Average Effective Clock",
        [(HardwareType.Cpu, SensorType.Load, "CPU Total")] = "Total CPU Usage", [(HardwareType.Cpu, SensorType.Load, "CPU Core Max")] = "Max CPU/Thread Usage",
        [(HardwareType.Cpu, SensorType.Temperature, "Core (Tctl/Tdie)")] = "CPU (Tctl/Tdie)", [(HardwareType.Cpu, SensorType.Temperature, "Core (Tctl)")] = "CPU (Tctl)", [(HardwareType.Cpu, SensorType.Temperature, "Core (Tdie)")] = "CPU (Tdie)", [(HardwareType.Cpu, SensorType.Temperature, "CPU Package")] = "CPU Package",
        [(HardwareType.Cpu, SensorType.Power, "Package")] = "CPU Package Power", [(HardwareType.Cpu, SensorType.Power, "CPU Package")] = "CPU Package Power",
        [(HardwareType.Network, SensorType.Throughput, "Download Speed")] = "Current DL rate", [(HardwareType.Network, SensorType.Throughput, "Upload Speed")] = "Current UP rate", [(HardwareType.Network, SensorType.Data, "Data Downloaded")] = "Total DL", [(HardwareType.Network, SensorType.Data, "Data Uploaded")] = "Total UP",
        [(HardwareType.Cpu, SensorType.Temperature, "CCD1 (Tdie)")] = "CPU CCD1 (Tdie)", [(HardwareType.Cpu, SensorType.Temperature, "CCD2 (Tdie)")] = "CPU CCD2 (Tdie)"
    };
    static readonly Dictionary<(SensorType, string), string> Card = new()
    {
        [(SensorType.Clock, "GPU Core")] = "GPU Clock", [(SensorType.Clock, "GPU Memory")] = "GPU Memory Clock (effective)" /* HWiNFO64 divides it by the data rate of the memory */, [(SensorType.Load, "GPU Core")] = "GPU Core Load", [(SensorType.Load, "GPU Memory Controller")] = "GPU Memory Controller Load",
        [(SensorType.Load, "GPU Video Engine")] = "GPU Video Engine Load", [(SensorType.Load, "GPU Bus")] = "GPU Bus Load", [(SensorType.Load, "GPU Memory")] = "GPU Memory Usage", [(SensorType.Temperature, "GPU Core")] = "GPU Temperature",
        [(SensorType.Temperature, "GPU Hot Spot")] = "GPU Hot Spot Temperature", [(SensorType.Temperature, "GPU Memory Junction")] = "GPU Memory Junction Temperature", [(SensorType.Power, "GPU Package")] = "GPU Power", [(SensorType.Voltage, "GPU Core Voltage")] = "GPU Core Voltage",
        [(SensorType.Fan, "GPU Fan 1")] = "GPU Fan1", [(SensorType.Fan, "GPU Fan 2")] = "GPU Fan2", [(SensorType.Control, "GPU Fan 1")] = "GPU Fan1", [(SensorType.Control, "GPU Fan 2")] = "GPU Fan2", [(SensorType.SmallData, "GPU Memory Free")] = "GPU Memory Available", [(SensorType.SmallData, "GPU Memory Used")] = "GPU Memory Allocated",
        [(SensorType.SmallData, "D3D Dedicated Memory Used")] = "GPU D3D Memory Dedicated", [(SensorType.SmallData, "D3D Shared Memory Used")] = "GPU D3D Memory Dynamic", [(SensorType.Load, "D3D 3D")] = "GPU D3D Usage", [(SensorType.Load, "GPU Power")] = "Total GPU Power (normalized) [% of TDP]", [(SensorType.Load, "GPU Board Power")] = "Total GPU Power [% of TDP]"
    };

    public static string Unit(SensorType type) => type switch
    {
        SensorType.Voltage => "V", SensorType.Current => "A", SensorType.Power => "W", SensorType.Clock => "MHz", SensorType.Temperature => "°C", SensorType.Load or SensorType.Control or SensorType.Level or SensorType.Humidity => "%", SensorType.Frequency => "Hz",
        SensorType.Fan => "RPM", SensorType.Flow => "L/h", SensorType.Factor => "x", SensorType.Data => "GB", SensorType.SmallData => "MB", SensorType.Throughput => "MB/s", SensorType.TimeSpan => "s", SensorType.Timing => "ns", SensorType.Energy => "mWh", SensorType.Noise => "dBA", _ => ""
    };

    /// <summary>What the inputs of the sensor chip are connected to differs between boards, and only its maker knows. These were compared with HWiNFO64 on the board itself. The factor undoes the resistors in front of an input.</summary>
    static readonly Dictionary<string, Dictionary<(SensorType, int), (string Name, double Factor)>> Boards = new()
    {
        ["TUF GAMING B850M-PLUS WIFI"] = new()
        {
            [(SensorType.Voltage, 1)] = ("+12V", 12), [(SensorType.Voltage, 2)] = ("AVSB", 1), [(SensorType.Voltage, 3)] = ("3VCC", 1), [(SensorType.Voltage, 4)] = ("+5V", 5), [(SensorType.Voltage, 5)] = ("VIN8", 1), [(SensorType.Voltage, 6)] = ("VIN4", 1), [(SensorType.Voltage, 7)] = ("3VSB", 1), [(SensorType.Voltage, 8)] = ("VBAT", 1),
            [(SensorType.Voltage, 9)] = ("VTT", 2), [(SensorType.Voltage, 10)] = ("CPU VDDIO / MC", 2), [(SensorType.Voltage, 11)] = ("VMISC", 2), [(SensorType.Fan, 0)] = ("Chassis1", 1), [(SensorType.Fan, 1)] = ("CPU", 1), [(SensorType.Fan, 2)] = ("Chassis2", 1), [(SensorType.Fan, 3)] = ("Chassis3", 1), [(SensorType.Fan, 4)] = ("CPU_OPT", 1),
            [(SensorType.Fan, 5)] = ("Chassis4", 1), [(SensorType.Fan, 6)] = ("AIO Pump", 1), [(SensorType.Temperature, 0)] = ("CPU Package", 1), [(SensorType.Temperature, 2)] = ("Motherboard", 1)
        }
    };
    /// <summary>The name and the factor of an input on a board that was compared, or null.</summary>
    public static (string Name, double Factor)? OnBoard(string board, SensorType type, int index) => Boards.FirstOrDefault(b => board.IndexOf(b.Key, StringComparison.OrdinalIgnoreCase) >= 0).Value is { } known && known.TryGetValue((type, index), out var found) ? found : null;

    static bool IsCard(HardwareType t) => t is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;

    public static string Of(HardwareType hardware, SensorType type, string name)
    {
        if (hardware == HardwareType.Cpu && Core(name) is var (core, thread, rest) && core.Length > 0)
            return type switch
            {
                SensorType.Clock when rest == "" => $"{core} Clock", SensorType.Load => $"{core}{thread} Usage", SensorType.Voltage when rest is "VID" or "" => $"{core} VID", SensorType.Power => $"{core} Power", SensorType.Factor => $"{core} Ratio",
                SensorType.Temperature when rest == "" => $"{core} Temperature", _ => $"{core}{thread} {rest}".TrimEnd()
            };
        if (hardware == HardwareType.Memory && type == SensorType.Temperature && name.StartsWith("DIMM", StringComparison.Ordinal)) return "SPD Hub Temperature";
        return Known.TryGetValue((hardware, type, name), out string? known) || IsCard(hardware) && Card.TryGetValue((type, name), out known) ? known : type switch
        {
            SensorType.Control when !name.EndsWith("Control", StringComparison.Ordinal) => name + " Control", SensorType.Load when hardware == HardwareType.Storage => name, _ => name
        };
    }

    /// <summary>"CPU Core #3 Thread #2" is "Core 2" and " T1". Intel's cores of two kinds are "P-core" and "E-core".</summary>
    /// <summary>
    /// The names of all cores in the order in which LibreHardwareMonitor counts them, when a CPU has two kinds. It counts each kind from 1, HWiNFO64 goes on counting after the P-cores. Null
    /// for a CPU with one kind.
    /// </summary>
    internal static List<string>? Kinds(IEnumerable<string> clocks)
    {
        List<string> all = clocks.Select(n => Core(n)).Where(c => c.Core.Length > 0 && c.More == "").Select(c => c.Core).ToList(); int fast = all.Count(c => c[0] == 'P'); if (fast == 0 || fast == all.Count) return null;
        return all.Select(c => c[0] == 'E' ? AfterFast(c, fast) : c).ToList();
    }

    static string AfterFast(string core, int fast) => $"E-core {(int.Parse(core.Substring(7), CultureInfo.InvariantCulture) + fast).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The usage of each core has only its number, and the other values of an E-core the number within its kind.</summary>
    internal static string WithKind(string name, List<string>? kinds, bool twice)
    {
        if (kinds == null) return name; Match m = Regex.Match(name, @"^(Core|E-core) (\d+)( T\d+)?( Usage)?"); if (!m.Success) return name; int n = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        string core = m.Groups[1].Value == "E-core" ? AfterFast($"E-core {n}", kinds.Count(k => k[0] == 'P')) : m.Groups[4].Success && n < kinds.Count ? kinds[n] : $"Core {n}";
        return core + (m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Success && twice ? " T0" : "") + name.Substring(m.Groups[1].Length + 1 + m.Groups[2].Length + m.Groups[3].Length);
    }

    internal static (string Core, string Thread, string More) Core(string name)
    {
        Match m = Regex.Match(name, @"^(?:CPU )?(?:(Core)|([PE])-Core) #(\d+)(?: Thread #(\d+))?(?: \((?:SMU|Effective)\)| (.+))?\z"); if (!m.Success) return ("", "", "");
        string N(int group) => (int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture) - 1).ToString(CultureInfo.InvariantCulture);
        string rest = name.EndsWith("(Effective)", StringComparison.Ordinal) ? "Effective" : m.Groups[5].Value;
        return ($"{(m.Groups[2].Success ? $"{m.Groups[2].Value}-core" : "Core")} {N(3)}", m.Groups[4].Success ? $" T{N(4)}" : "", rest);
    }
}
