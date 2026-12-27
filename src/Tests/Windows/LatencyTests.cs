using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Cs2Benchmark.Latency;
using EventRecord = Cs2Benchmark.Latency.Native.EventRecord;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Our own cs2-latency. The events are made up, in the form in which the Windows kernel sends them.</summary>
public sealed class LatencyTests : IDisposable
{
    const ulong Ndis = 0xFFFFF80000010000, Nvidia = 0xFFFFF80000030000, Size = 0x1000;
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();

    /// <summary>Sends events to a measurement. All times are in microseconds after <see cref="Zero"/>, so an event can be before it too.</summary>
    sealed unsafe class Kernel
    {
        static readonly Guid Perf = new("ce1dbfb4-137e-4da6-87b0-3f59aa102cbc"), Threads = new("3d6fa8d1-fe05-11d0-9dda-00c04fd7ba7c"), Processes = new("3d6fa8d0-fe05-11d0-9dda-00c04fd7ba7c"), Images = new("2cb15d1d-5fc1-11d2-abe1-00a0c911f518"), Faults = new("3d6fa8d3-fe05-11d0-9dda-00c04fd7ba7c");
        public readonly Measurement Data = new(4); public long Zero = Stopwatch.GetTimestamp() - 100 * Stopwatch.Frequency;
        public long At(double us) => Zero + (long)Math.Round(us * Stopwatch.Frequency / 1e6);
        public Kernel Measure(double from = 0, double to = 60e6) { Data.Begin(At(from)); Data.End(At(to)); return this; }

        void Send(Guid provider, byte kind, double at, int cpu, params object[] parts)
        {
            using var bytes = new MemoryStream(); using var w = new BinaryWriter(bytes);
            foreach (object o in parts) switch (o) { case long v: w.Write(v); break; case ulong v: w.Write(v); break; case uint v: w.Write(v); break; case byte v: w.Write(v); break; case byte[] v: w.Write(v); break; default: throw new ArgumentException(o.GetType().Name); }
            byte[] all = bytes.ToArray(); fixed (byte* data = all) { var r = new EventRecord { Provider = provider, Opcode = kind, Time = At(at), Flags = 0x200, CpuOrMore = (ushort)cpu, DataLength = (ushort)all.Length, Data = data }; Data.Read(&r); }
        }

        public void Dpc(double from, double us, ulong routine, int cpu = 0, byte kind = 68) => Send(Perf, kind, from + us, cpu, At(from), routine);
        public void Isr(double from, double us, ulong routine, int cpu = 0, bool message = false) => Send(Perf, message ? (byte)50 : (byte)67, from + us, cpu, At(from), routine, new byte[4]);
        public void Clock(double at, int cpu = 0) => Send(Perf, 79, at, cpu);
        public void Ready(double at, uint thread, int cpu = 0, byte flags = 1) => Send(Threads, 50, at, cpu, thread, (byte)0, (byte)0, flags, (byte)0);
        public void Switch(double at, uint thread, int cpu = 0) => Send(Threads, 36, at, cpu, thread, 0u, new byte[16]);
        public void Thread(uint thread, uint process) => Send(Threads, 3, 0, 0, process, thread, new byte[40]);
        public void Fault(double from, double us, uint thread) => Send(Faults, 32, from + us, 0, At(from), 0L, 0L, 0L, thread, 4096u);
        public void Image(ulong at, ulong size, string path, uint process = 0) => Send(Images, 3, 0, 0, at, size, process, new byte[36], Encoding.Unicode.GetBytes(path + "\0"));
        /// <summary>The user of a program is either four empty bytes, or a header of 16 bytes and a number with a changing length.</summary>
        public void Program(uint id, string name, bool user) => Send(Processes, 3, 0, 0, 1UL, id, 0u, 0u, 0u, 0UL, 0u, user ? new byte[] { 1 }.Concat(new byte[15]).Concat(new byte[] { 1, 5 }).Concat(new byte[26]).ToArray() : new byte[4], Encoding.ASCII.GetBytes(name + "\0"), Encoding.Unicode.GetBytes("its command line\0"));
        public void CutOff() { foreach (Guid g in new[] { Perf, Threads, Processes, Images, Faults }) for (int kind = 0; kind < 80; kind++) if (g != Perf || kind != 79) Send(g, (byte)kind, 10, 0, new byte[3]); }
    }

    static Kernel WithDrivers() { var k = new Kernel(); k.Image(Nvidia, Size, @"\SystemRoot\System32\DriverStore\nvlddmkm.sys"); k.Image(Ndis, Size, @"\SystemRoot\System32\drivers\ndis.sys"); return k; }
    static Cs2Benchmark.Latency.Driver Of(Kernel k, string file) => k.Data.Drivers.Single(d => d.File == file);
    static string Show(Work w) => FormattableString.Invariant($"{w.Count} {w.Longest:0.#} {w.Total:0.#}");

    [Fact]
    public void DPCs_are_added_up_for_each_driver_and_each_CPU()
    {
        Kernel k = WithDrivers().Measure(); k.Dpc(100, 10, Ndis + 16); k.Dpc(200, 30, Nvidia, 1, 66); k.Dpc(300, 600, Nvidia + 8, 1, 69); k.Dpc(1000, 250, Nvidia, 3); k.Dpc(5000, 10, Ndis, 4); // there are only the CPUs 0 to 3
        Assert.Equal(("1 10 10", "3 600 880", "0 0 0"), (Show(Of(k, "ndis.sys").Dpc), Show(Of(k, "nvlddmkm.sys").Dpc), Show(Of(k, "nvlddmkm.sys").Isr))); Assert.Equal(new[] { "1 10 10", "2 600 630", "0 0 0", "1 250 250" }, k.Data.Cpus.Select(c => Show(c.Dpc)));
        Assert.Equal(new long[] { 1, 1, 1, 0, 0, 0 }, Of(k, "nvlddmkm.sys").Dpc.Groups); // a limit belongs to the group above it
        Assert.Equal(new[] { "600 nvlddmkm.sys 1", "250 nvlddmkm.sys 3", "30 nvlddmkm.sys 1", "10 ndis.sys 0" }, k.Data.Longest.Select(l => FormattableString.Invariant($"{l.Us:0.#} {l.Driver} {l.Cpu}"))); Assert.Equal(k.At(300) * 1000.0 / Stopwatch.Frequency, k.Data.Longest[0].At, tolerance: 0.001); // when it began. Rounding both to 3 digits failed when they were on two sides of a half
    }

    [Fact]
    public void The_longest_routines_are_kept_in_order()
    {
        Kernel k = WithDrivers().Measure(); for (int i = 0; i < 200; i++) k.Dpc(1000 * i, 1 + i * 37 % 200, Ndis);
        Assert.Equal(Enumerable.Range(151, 50).Reverse().Select(i => (double)i), k.Data.Longest.Select(l => Math.Round(l.Us, 3)));
    }

    [Fact]
    public void An_interrupt_that_is_sent_as_a_message_is_counted_too()
    {
        Kernel k = WithDrivers().Measure(); k.Isr(100, 5, Ndis, 2); k.Isr(200, 9, Ndis, 2, message: true); k.Isr(300, 7, Nvidia, 0, message: true);
        Assert.Equal(("2 9 14", "1 7 7", "1 5 5"), (Show(Of(k, "ndis.sys").Isr), Show(Of(k, "nvlddmkm.sys").Isr), Show(k.Data.LineIsr))); Assert.Equal(("2 9 14", "0 0 0"), (Show(k.Data.Cpus[2].Isr), Show(k.Data.Cpus[2].Dpc))); Assert.All(k.Data.Longest, l => Assert.True(l.Isr));
    }

    [Fact]
    public void A_routine_belongs_to_the_driver_around_its_address()
    {
        Kernel k = WithDrivers().Measure(); k.Image(Ndis, Size, "again.sys"); k.Image(0x7FF600000000, Size, @"C:\game.exe"); k.Image(0xFFFFF80000050000, Size, "of a program.sys", process: 7); Assert.Equal(2, k.Data.Drivers.Count);
        k.Dpc(100, 1, Ndis); k.Dpc(200, 1, Ndis + Size - 1); k.Dpc(300, 1, Ndis + Size); k.Dpc(400, 1, Ndis - 1); k.Dpc(500, 1, Nvidia + Size); k.Dpc(600, 1, Nvidia); k.Dpc(700, 1, 0); Assert.Equal((2, 1, 4), (Of(k, "ndis.sys").Dpc.Count, Of(k, "nvlddmkm.sys").Dpc.Count, k.Data.Unknown.Dpc.Count));
        k.Image(Ndis - Size, Size, "late.sys"); k.Dpc(800, 1, Ndis - 1); k.Dpc(900, 1, Ndis); Assert.Equal((1, 3), (Of(k, "late.sys").Dpc.Count, Of(k, "ndis.sys").Dpc.Count)); // one that Windows loads during the test
    }

    [Fact]
    public void Only_what_ends_within_the_measured_time_counts()
    {
        Kernel k = WithDrivers(); k.Dpc(100, 5, Ndis); Assert.Equal((0, 0), (Of(k, "ndis.sys").Dpc.Count, k.Data.Seconds)); k.Measure(1000, 2000); Assert.Equal(0.001, k.Data.Seconds, 6);
        foreach (double end in new[] { 999.0, 1000, 1500, 2000, 2001 }) { k.Dpc(end - 10, 10, Ndis); k.Isr(end - 10, 10, Ndis); k.Fault(end - 10, 10, 5); } // the second one began before the start
        Assert.Equal((3, 3, 3, 3, 6), (Of(k, "ndis.sys").Dpc.Count, Of(k, "ndis.sys").Isr.Count, k.Data.LineIsr.Count, k.Data.Programs.Values.Sum(p => p.Faults), k.Data.Longest.Count));
    }

    [Fact]
    public void Page_faults_belong_to_the_program_of_the_thread()
    {
        Kernel k = new Kernel().Measure(); k.Program(7, "cs2.exe", true); k.Program(8, "System", false); k.Thread(50, 7); k.Thread(60, 8); k.Thread(70, 9); k.Fault(100, 400, 50); k.Fault(900, 100, 50); k.Fault(100, 20, 60); k.Fault(100, 20, 70); k.Fault(100, 20, 80); k.Thread(50, 8); k.Fault(2000, 20, 50); // Windows uses the number of a thread again
        Assert.Equal(new[] { "cs2.exe 2 400 500", "System 2 20 40", "process 9 1 20 20", "unknown 1 20 20" }, new[] { 7u, 8u, 9u, uint.MaxValue }.Select(id => k.Data.Programs[id]).Select(p => FormattableString.Invariant($"{p.Name} {p.Faults} {p.Longest:0.#} {p.Total:0.#}")));
    }

    [Fact]
    public void An_event_that_is_cut_off_is_left_out()
    {
        Kernel k = WithDrivers().Measure(); k.CutOff(); Assert.Equal((2, 0, 0, 0), (k.Data.Drivers.Count, k.Data.Programs.Count, k.Data.Longest.Count, k.Data.Cpus.Sum(c => c.Dpc.Count + c.Isr.Count)));
    }

    /// <summary>The thread that sleeps again and again has ended, so its last sleep stays the last one. Zero is the moment at which that was over.</summary>
    static (Kernel, uint) Sleeper() { var p = new Probe(); Thread.Sleep(20); p.Dispose(); Thread.Sleep(5); var k = new Kernel { Zero = p.DueBefore(Stopwatch.GetTimestamp()) }; Assert.NotEqual(0, k.Zero); k.Data.Watch(p); return (k.Measure(-1e6, 3000), p.ThreadId); }
    static string Delays(Kernel k) => FormattableString.Invariant($"{k.Data.ToDpc.Count} {k.Data.ToDpc.Highest:0.#}, {k.Data.ToProgram.Count} {k.Data.ToProgram.Highest:0.#}");

    [Fact]
    public void A_program_waits_from_the_interrupt_of_the_clock_until_it_runs()
    {
        (Kernel k, uint id) = Sleeper(); k.Clock(-400, 2); k.Clock(100, 2); k.Clock(102, 1); k.Ready(103, id, 2); k.Switch(105, id + 1, 2); Assert.Equal("1 3, 0 0", Delays(k)); // another thread runs first
        k.Switch(108, id, 2); k.Switch(300, id, 2); Assert.Equal("1 3, 1 8", Delays(k)); // the second time it did not sleep on its timer
        k.Clock(600, 2); k.Ready(610, id + 1, 2); k.Switch(620, id, 2); k.Ready(630, id, 2, flags: 0); k.Switch(640, id, 2); Assert.Equal("1 3, 1 8", Delays(k)); // another thread was woken, and then it was not the timer
        k.Clock(1000, 2); k.Ready(1004, id, 2); k.Switch(1020, id, 3); Assert.Equal("2 4, 2 20", Delays(k)); Assert.Equal((3.5, 14.0), (Math.Round(k.Data.ToDpc.Average, 1), Math.Round(k.Data.ToProgram.Average, 1))); // it may run on another CPU
        k.Clock(4000, 2); k.Ready(4010, id, 2); k.Switch(4100, id, 2); Assert.Equal("2 4, 2 20", Delays(k)); // after the end
    }

    [Fact]
    public void Without_an_interrupt_after_the_sleep_the_delay_is_not_known()
    {
        (Kernel k, uint id) = Sleeper(); k.Ready(5, id); k.Clock(-3); k.Ready(10, id); k.Switch(12, id); Assert.Equal("0 0, 0 0", Delays(k));
    }

    /// <summary>A long DPC keeps the timers waiting, and the clock interrupts it several times. Counted from the last one, exactly the long delays would be missed.</summary>
    [Fact]
    public void A_long_DPC_is_part_of_the_delay()
    {
        void Try(string expected, Action<Kernel> dpcs) { (Kernel k, uint id) = Sleeper(); foreach (double t in new[] { -400.0, 100, 600, 1100 }) k.Clock(t); dpcs(k); k.Ready(1112, id); k.Switch(1120, id); Assert.Equal(expected, Delays(k)); }
        Try("1 12, 1 20", _ => { }); Try("1 1012, 1 1020", k => k.Dpc(90, 1020, Ndis)); Try("1 512, 1 520", k => k.Dpc(500, 610, Ndis)); Try("1 1012, 1 1020", k => { k.Dpc(90, 500, Ndis); k.Isr(593, 200, Ndis); k.Dpc(795, 315, Ndis); }); // several without a gap
        Try("1 512, 1 520", k => { k.Dpc(90, 400, Ndis); k.Dpc(550, 560, Ndis); }); Try("1 12, 1 20", k => k.Dpc(90, 1020, Ndis, cpu: 1)); Try("1 1012, 1 1020", k => k.Dpc(-450, 1560, Ndis)); // with a gap, on another CPU, and since before the end of the sleep
    }

    [Fact]
    public void Its_report_is_read_like_one_of_LatencyMon()
    {
        (Kernel k, uint id) = Sleeper(); k.Measure(-60e6 + 1500, 1500); k.Image(Nvidia, Size, @"\SystemRoot\System32\DriverStore\nvlddmkm.sys"); k.Image(Ndis, Size, @"\SystemRoot\System32\drivers\ndis.sys"); k.Program(7, "cs2.exe", true); k.Thread(50, 7); k.Fault(-900, 100, 50); k.Fault(-700, 100, 50);
        for (int i = 0; i < 1000; i++) k.Dpc(-2e6 + 1000 * i, 200, Ndis + 4, 1); k.Dpc(-5e6, 612.5, Nvidia, 2); k.Isr(-4e6, 41.25, Ndis); k.Isr(-3e6, 55.5, Ndis, message: true); k.Clock(100); k.Ready(103, id); k.Switch(312, id);
        string prefix = tmp["details-latencymon"]; new Latency.Report(k.Data, 0).Save(prefix); Assert.Equal(new[] { "-drivers.csv", "-longest.csv", "-processes.csv", "-report.txt" }, Directory.GetFiles(tmp.Path).Select(f => f.Substring(prefix.Length)).OrderBy(f => f, StringComparer.Ordinal));
        DpcReport r = DpcReport.Read(prefix + "-report.txt"); Assert.Equal((DpcReport.Own, 60, 612.5, "nvlddmkm.sys", "ndis.sys"), (r.Program, r.Seconds, r.LongestDpc, r.LongestDriver, r.TotalDriver)); Assert.Equal((55.5, 212, 2), (r.LongestIsr, r.Process, r.Faults));
        Assert.Equal((200000 + 612.5) / 1e4 / 60 / 4, r.TotalDpc!.Value, 6); Assert.Equal(new[] { new CpuDpc(0, 0), new CpuDpc(1, 0.2), new CpuDpc(2, 0.000613), new CpuDpc(3, 0) }, r.Cpus.Select(c => c with { Seconds = Math.Round(c.Seconds, 6) })); Assert.Equal(1, r.TopCpu); // 612.5 is written with 6 digits after the point, in seconds
        List<string> text = File.ReadAllLines(prefix + "-report.txt").ToList(); Assert.Contains(text, l => l.StartsWith("Driver with highest DPC total execution time:") && l.Contains("ndis.sys - ")); Assert.DoesNotContain(text, l => l.Contains("Windows dropped")); Assert.Contains("a routine of nvlddmkm.sys kept CPU 2 busy for 61", string.Join("\n", text)); // with what Windows knows about the file
        CsvTable t = CsvTable.Read(prefix + "-drivers.csv"); Assert.Equal(new[] { "ndis.sys 1000 2", "nvlddmkm.sys 1 0" }, t.Rows.Select(d => $"{d["Driver"]} {d["DpcCount"]} {d["IsrCount"]}")); Assert.Equal("cs2.exe 2", string.Join(" ", CsvTable.Read(prefix + "-processes.csv").Rows.Select(p => $"{p["Process"]} {p["HardPageFaults"]}")));
        new Latency.Report(k.Data, 12).Save(prefix); Assert.Contains("Windows dropped 12 events, so the numbers are too low.", File.ReadAllText(prefix + "-report.txt"));
    }

    [Fact]
    public void The_faults_of_an_ended_program_stay_when_its_number_is_used_again()
    {
        var k = new Kernel(); k.Program(500, "updater.exe", false); k.Thread(7, 500); k.Measure(); for (int i = 0; i < 40; i++) k.Fault(100 * i, 10, 7); k.Program(500, "other.exe", false); k.Thread(8, 500); k.Fault(9000, 10, 8);
        string prefix = tmp["again"]; new Report(k.Data, 0).Save(prefix); Assert.Equal(41, DpcReport.Read(prefix + "-report.txt").Faults); Assert.Equal(new[] { "updater.exe,500,40", "other.exe,500,1" }, File.ReadAllLines(prefix + "-processes.csv").Skip(1).Select(l => string.Join(",", l.Split(',').Take(3))));
    }

    [Theory]
    [InlineData(0x200, 300, 300)] // Windows says that both bytes are the number
    [InlineData(0, 0x0802, 2)] // the second byte is something else
    public void The_number_of_the_CPU_can_be_larger_than_a_byte(int flags, int bytes, int cpu) => Assert.Equal(cpu, new EventRecord { Flags = (ushort)flags, CpuOrMore = (ushort)bytes }.Cpu);

    /// <summary>With the real program. The numbers would look good, only too low.</summary>
    [WindowsFact(NeedsWindows = true)]
    public void A_trace_that_somebody_else_ended_gives_no_report()
    {
        var at = new Installation { OwnLatency = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cs2-latency.exe"), Session = "CS2BenchTest" + Guid.NewGuid().ToString("N"), StateFolder = tmp["state"] }; string prefix = tmp["latencymon"]; using var stop = new StopSignal(at.Session);
        try
        {
            using OwnLatency own = OwnLatency.Open(at, prefix, stop); own.StartMeasuring(); stop.Wait(300); Assert.NotNull(OwnLatency.EndOld(at)); stop.Wait(300);
            string why = Assert.ThrowsAny<Exception>(() => { own.StopMeasuring(); own.Save(prefix); }).Message; Assert.Contains("another program ended the trace", why); Assert.False(File.Exists(prefix + "-report.txt"));
        }
        finally { OwnLatency.EndOld(at); } // Windows would go on with it until it is started again
    }

    /// <summary>The real program, for two seconds. It looks at Windows itself and starts nothing else. This also shows that the stand-in answers like it.</summary>
    [WindowsFact(NeedsWindows = true)]
    public void The_engine_and_our_program_understand_each_other()
    {
        var at = new Installation { OwnLatency = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cs2-latency.exe"), Session = "CS2BenchTest" + Guid.NewGuid().ToString("N"), StateFolder = tmp["state"] }; string prefix = tmp["a folder/latencymon"]; using var stop = new StopSignal(at.Session);
        Encoding? usual = null; try { usual = Console.InputEncoding; Console.InputEncoding = Encoding.UTF8; } catch (IOException) { } // as on a PC that is set to UTF-8, where .NET puts a mark before the first command. Without a console it stays as it is
        try
        {
            using OwnLatency own = OwnLatency.Open(at, prefix, stop); own.StopMeasuring(); own.StartOnce(); own.StartOnce(); stop.Wait(300); own.StopMeasuring(); own.Prepare(); /* the first try was spoiled */ own.StartOnce(); stop.Wait(1200); own.StopMeasuring(); own.StopMeasuring(); own.Save(prefix); own.Close(); own.Close();
            DpcReport r = DpcReport.Read(prefix + "-report.txt"); Assert.Equal((DpcReport.Own, 1), (r.Program, r.Seconds)); Assert.Equal(Environment.ProcessorCount, r.Cpus.Count); Assert.True(r.LongestDpc > 0 && r.TotalDriver.Length > 0, File.ReadAllText(prefix + "-report.txt")); Assert.Null(OwnLatency.EndOld(at)); // it has ended its trace
            using OwnLatency other = OwnLatency.Open(at, prefix, stop); other.StartMeasuring(); stop.Stop(false); other.StopMeasuring(); other.Close(); Assert.Null(OwnLatency.EndOld(at)); Assert.Throws<StoppedException>(() => OwnLatency.Open(at, prefix, stop)); Assert.Null(OwnLatency.EndOld(at)); // also when the test is stopped while it measures or starts
        }
        finally { if (usual != null) Console.InputEncoding = usual; OwnLatency.EndOld(at); }
    }
}
