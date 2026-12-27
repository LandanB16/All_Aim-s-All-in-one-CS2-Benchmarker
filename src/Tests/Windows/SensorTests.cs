using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Cs2Benchmark.Sensors;
using LibreHardwareMonitor.Hardware;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Our own cs2-sensors. The sensors are made up, so these tests need no hardware and no driver, except for the last one.</summary>
public sealed class SensorTests : IDisposable
{
    static readonly string Home = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sensors");
    /// <summary>The program and its libraries are not beside the tests, because some of them have other versions there.</summary>
    static SensorTests() => AppDomain.CurrentDomain.AssemblyResolve += (_, e) => new[] { ".exe", ".dll" }.Select(end => Path.Combine(Home, new AssemblyName(e.Name).Name + end)).FirstOrDefault(File.Exists) is string file ? Assembly.LoadFrom(file) : null;

    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();

    [Fact]
    public void An_AMD_CPU_has_the_names_of_HWiNFO64()
    {
        string Of(SensorType type, string name) => Names.Of(HardwareType.Cpu, type, name);
        Assert.Equal(new[] { "Core 0 Clock", "Core 15 Clock", "Core Clocks (avg)", "Bus Clock" }, new[] { "Core #1", "Core #16", "Cores (Average)", "Bus Speed" }.Select(n => Of(SensorType.Clock, n))); // it counts from 0
        Assert.Equal(new[] { "Total CPU Usage", "Max CPU/Thread Usage", "Core 7 Usage", "Core 0 T0 Usage", "Core 0 T1 Usage" }, new[] { "CPU Total", "CPU Core Max", "CPU Core #8", "CPU Core #1 Thread #1", "CPU Core #1 Thread #2" }.Select(n => Of(SensorType.Load, n)));
        Assert.Equal(new[] { "CPU (Tctl/Tdie)", "CPU CCD1 (Tdie)" }, new[] { "Core (Tctl/Tdie)", "CCD1 (Tdie)" }.Select(n => Of(SensorType.Temperature, n))); Assert.Equal(("CPU Package Power", "Core 2 Power", "Core 2 VID"), (Of(SensorType.Power, "Package"), Of(SensorType.Power, "Core #3 (SMU)"), Of(SensorType.Voltage, "Core #3 VID")));
    }

    [Fact]
    public void An_Intel_CPU_has_cores_of_two_kinds()
    {
        string Of(SensorType type, string name) => Names.Of(HardwareType.Cpu, type, name);
        Assert.Equal(new[] { "P-core 0 Clock", "E-core 8 Clock" }, new[] { "P-Core #1", "E-Core #9" }.Select(n => Of(SensorType.Clock, n))); Assert.Equal(new[] { "P-core 0 T0 Usage", "P-core 0 T1 Usage", "E-core 8 Usage" }, new[] { "P-Core #1 Thread #1", "P-Core #1 Thread #2", "E-Core #9" }.Select(n => Of(SensorType.Load, n)));
        Assert.Equal(("P-core 0 Temperature", "P-core 0 Distance to TjMax", "CPU Package", "CPU Package Power"), (Of(SensorType.Temperature, "P-Core #1"), Of(SensorType.Temperature, "P-Core #1 Distance to TjMax"), Of(SensorType.Temperature, "CPU Package"), Of(SensorType.Power, "CPU Package")));
    }

    /// <summary>LibreHardwareMonitor counts each kind from 1 and gives the usage only the number of the core. HWiNFO64 goes on counting after the P-cores.</summary>
    [Fact]
    public void Cores_of_two_kinds_are_counted_like_in_HWiNFO64()
    {
        List<string>? kinds = Names.Kinds(new[] { "Bus Speed", "P-Core #1", "P-Core #2", "E-Core #1", "E-Core #2", "E-Core #3" }); Assert.Equal(new[] { "P-core 0", "P-core 1", "E-core 2", "E-core 3", "E-core 4" }, kinds);
        string Of(SensorType type, string name, bool twice = true) => Names.WithKind(Names.Of(HardwareType.Cpu, type, name), kinds, twice);
        Assert.Equal(new[] { "P-core 1 Clock", "E-core 2 Clock", "E-core 4 Temperature", "Bus Clock", "Core Clocks (avg)" }, new[] { Of(SensorType.Clock, "P-Core #2"), Of(SensorType.Clock, "E-Core #1"), Of(SensorType.Temperature, "E-Core #3"), Of(SensorType.Clock, "Bus Speed"), Of(SensorType.Clock, "Cores (Average)") });
        Assert.Equal(new[] { "P-core 0 T0 Usage", "P-core 1 T1 Usage", "E-core 2 T0 Usage", "Total CPU Usage" }, new[] { "CPU Core #1 Thread #1", "CPU Core #2 Thread #2", "CPU Core #3", "CPU Total" }.Select(n => Of(SensorType.Load, n))); Assert.Equal("E-core 2 Usage", Of(SensorType.Load, "CPU Core #3", false));
        Assert.Null(Names.Kinds(new[] { "CPU Core #1", "CPU Core #2" })); Assert.Equal("Core 1 Usage", Names.WithKind("Core 1 Usage", null, false));
    }

    [Theory]
    [InlineData("AMD64 Family 26 Model 68 Stepping 0", true, true)] // Zen 5
    [InlineData("AMD64 Family 25 Model 97 Stepping 2", true, false)] // Zen 4
    [InlineData("AMD64 Family 25 Model 33 Stepping 2", false, false)] // Zen 3, where it is right
    [InlineData("Intel64 Family 6 Model 183 Stepping 1", false, false)]
    public void What_LibreHardwareMonitor_reads_wrongly_is_left_out(string cpu, bool voltage, bool ratio) => Assert.Equal((voltage, ratio), Logger.Wrong(cpu));

    [Fact]
    public void An_NVIDIA_card_has_the_names_of_HWiNFO64()
    {
        string Of(SensorType type, string name) => $"{Names.Of(HardwareType.GpuNvidia, type, name)} [{Names.Unit(type)}]";
        Assert.Equal(new[] { "GPU Clock [MHz]", "GPU Core Load [%]", "GPU Temperature [\u00B0C]", "GPU Hot Spot Temperature [\u00B0C]", "GPU Power [W]", "GPU Fan1 [RPM]", "GPU Fan1 [%]" },
            new[] { Of(SensorType.Clock, "GPU Core"), Of(SensorType.Load, "GPU Core"), Of(SensorType.Temperature, "GPU Core"), Of(SensorType.Temperature, "GPU Hot Spot"), Of(SensorType.Power, "GPU Package"), Of(SensorType.Fan, "GPU Fan 1"), Of(SensorType.Control, "GPU Fan 1") });
        Assert.Equal("Something new", Names.Of(HardwareType.GpuNvidia, SensorType.Clock, "Something new")); Assert.Equal("GPU Core", Names.Of(HardwareType.Motherboard, SensorType.Clock, "GPU Core")); // only a card has these names
    }

    [Fact]
    public void A_cell_is_empty_a_number_or_Yes_and_No()
    {
        string Cell(double value, string format = "0.0") => new Column("x", "W", "d", () => value, format).Cell(); CultureInfo before = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = new CultureInfo("de-DE"); Assert.Equal(new[] { "", "", "61.5", "0.0", "-3.0", "1.234", "Yes", "No", "" }, new[] { Cell(double.NaN), Cell(double.PositiveInfinity), Cell(61.54), Cell(0), Cell(-3), Cell(1.2341, "0.000"), Cell(1, "yes"), Cell(0, "yes"), Cell(double.NaN, "yes") }); }
        finally { CultureInfo.CurrentCulture = before; }
        Assert.Equal("CPU (Tctl/Tdie) [\u00B0C]", new Column("CPU (Tctl/Tdie)", "\u00B0C", "d", () => 0).Head);
    }

    /// <summary>The log of a CPU without a second thread for each core: core 0 sleeps half of the time, and core 1 does only 90 % of what its clock promises.</summary>
    string MadeUpLog(int lines)
    {
        const string Cpu = "CPU [#0]: Made up", Card = "GPU: The \"best\", they say"; int line = 0; string file = tmp["hwinfo-full.csv"];
        var columns = new List<Column> { new("CPU (Tctl/Tdie)", "\u00B0C", Cpu, () => 60 + line % 2), new("Momentary Core 0 Clock", "MHz", Cpu, () => 1), new("Core Effective Clocks (avg)", "MHz", Cpu, () => 1), new("Core C0 Residency (avg)", "%", Cpu, () => 1), new("Performance Limit - Power", "Yes/No", Card, () => line % 4 == 0 ? 1 : 0, "yes"), new("GPU Power", "W", Card, () => line == 2 ? double.NaN : 200, "0.000"), new("Nothing", "V", "Board", () => double.NaN) };
        foreach (var (core, effective, awake) in new[] { (0, 2500.0, 50.0), (1, 4500.0, 100.0) }) { columns.Add(new($"Core {core} Clock", "MHz", Cpu, () => 5000)); columns.Add(new($"Core {core} Effective Clock", "MHz", Cpu, () => effective)); columns.Add(new($"Core {core} C0 Residency", "%", Cpu, () => awake)); }
        using var stop = new ManualResetEvent(false); using var log = new Logger(columns); int begun = 0; log.Write(file, 50, stop, () => begun++, () => { if (++line == lines) stop.Set(); }); Assert.Equal((1, lines), (begun, log.Lines)); return file;
    }

    [Fact]
    public void What_it_writes_is_read_like_a_log_of_HWiNFO64()
    {
        HwLog log = HwLog.Read(MadeUpLog(20)); Assert.Equal((20, 13), (log.Times.Length, log.Names.Length)); Assert.InRange(log.Interval(), 40, 70); Assert.InRange(Math.Abs((DateTime.Now - log.Times[^1]).TotalSeconds), 0, 30);
        Assert.Equal(("CPU (Tctl/Tdie) [\u00B0C]", "CPU [#0]: Made up", new SensorStats(60, 60.5, 61, 20)), (log.Names[0], log.Devices[0], log.Stats(0))); Assert.Equal(("Performance Limit - Power [Yes/No]", "GPU: The 'best', they say", 25), (log.Names[4], log.Devices[4], log.Stats(4).Average)); // a comma does not move the columns
        Assert.Equal((19, 200), (log.Stats(5).Readings, log.Stats(5).Average)); Assert.True(double.IsNaN(log.Values[5][2])); Assert.Equal((0, "Board"), (log.Stats(6).Readings, log.Devices[6])); // a missing value is not a zero
    }

    [Fact]
    public void Its_log_shows_whether_a_core_is_stretching()
    {
        HwLog log = HwLog.Read(MadeUpLog(20)); Assert.Equal("Core 0 100, Core 1 90", string.Join(", ", CoreSpeed.From(log).Select(s => $"{s.Core} {s.Percent}")));
        HwSummary h = HwSummary.Save(tmp["hwinfo"], log.Times[0], log.Times[^1], HwSummary.Own); CsvTable t = CsvTable.Read(tmp["hwinfo-summary.csv"]); Assert.Equal(("cs2-sensors", 13, 20), (HwSummary.ProgramOf(t), h.Sensors, h.Readings));
        Assert.Equal("CPU [#0]: Made up|CPU (Tctl/Tdie)|\u00B0C|60|60.5|61", string.Join("|", new[] { "Device", "Sensor", "Unit", "Min", "Average", "Max" }.Select(c => t.Rows[0][c]))); Assert.Equal(("% of the time", ""), (t.Rows[4]["Unit"], t.Rows[6]["Average"]));
    }

    /// <summary>The real program, for two seconds. It reads the sensors of this PC and starts nothing else. This also shows that the stand-in answers like it. Without the driver it says so and logs what there is.</summary>
    [WindowsFact(NeedsWindows = true)]
    public void The_engine_and_our_program_understand_each_other()
    {
        var at = new Installation { OwnSensors = Path.Combine(Home, "cs2-sensors.exe") }; var said = new List<string>(); using var stop = new StopSignal("test" + Guid.NewGuid().ToString("N")); var own = new OwnSensors(at, new Reporter(m => said.Add(m.Text)), stop); string file = tmp["a folder/hwinfo-full.csv"]; Directory.CreateDirectory(tmp["a folder"]);
        DateTime from = default, to = default; Assert.Equal(7, own.During(file, () => { from = DateTime.Now; Thread.Sleep(2000); to = DateTime.Now; return 7; })); Assert.False(Programs.IsRunning("cs2-sensors")); bool driver = !OwnSensors.Problems(at).Any();
        if (driver) Assert.Empty(said); else Assert.StartsWith("cs2-sensors says: The driver PawnIO is not installed", Assert.Single(said));
        HwLog log = HwLog.Read(file); Assert.InRange(log.Times.Count(t => t >= from && t <= to), 5, 9); Assert.Contains("Physical Memory Used [MB]", log.Names); Assert.All(log.Devices, d => Assert.NotEqual("", d)); if (driver) Assert.Contains(log.Names, n => n.EndsWith("[\u00B0C]"));
        Assert.Throws<StoppedException>(() => own.During(file, () => { stop.Stop(false); stop.Check(); return 0; })); Assert.False(Programs.IsRunning("cs2-sensors")); Assert.Contains(",,", File.ReadAllLines(file).Last()); // also then it finishes its log
        string why = Assert.Throws<StoppedException>(() => own.During(file, () => 0)).Message; Assert.Contains("You stopped", why); Assert.False(Programs.IsRunning("cs2-sensors")); // while it still looks for the hardware
    }
}
