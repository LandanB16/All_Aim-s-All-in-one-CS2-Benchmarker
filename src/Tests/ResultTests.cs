using System.Globalization;
using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

public sealed class ResultTests : IDisposable
{
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();

    /// <summary>The highest value is still told, because an average can hide it.</summary>
    [Fact]
    public void Several_latency_runs_are_averaged()
    {
        static DpcReport One(double longest, string driver, double cpu1) => DpcReport.Parse(FormattableString.Invariant($"CS2 Benchmark latency report\r\nCS2 Benchmark has been analyzing your system for  00:00:10  (hh:mm:ss)\r\nHighest DPC routine execution time (us):   {longest}\r\nDriver with highest DPC routine execution time:   {driver} - x\r\nCPU 0 DPC total execution time (s):   1\r\nCPU 1 DPC total execution time (s):   {cpu1}\r\n"));
        DpcReport one = One(100, "a.sys", 0.5), both = DpcReport.Average(new[] { one, One(600, "b.sys", 5.5) }); Assert.Equal((2, 350, 600, "b.sys", 1, 75, 30), (both.Runs, both.LongestDpc, both.HighestDpc, both.LongestDriver, both.TopCpu, both.TopShare, both.TopLoad)); Assert.Same(one, DpcReport.Average(new[] { one }));
        Assert.StartsWith("Averages of 1 cs2-latency run before and 2 after, so small differences can be chance. The longest DPC of all newer runs was 600 \u00B5s. Longest DPC: a.sys, then b.sys.", DpcReport.Note(one, both)); Assert.StartsWith("One cs2-latency run each, so small", DpcReport.Note(one, one));
    }

    /// <summary>A long routine only counts when it took a good part of the extra time.</summary>
    [Fact]
    public void A_long_driver_routine_is_shown_at_the_frame_that_it_held_up()
    {
        var frames = new List<string> { "SwapChainAddress,PresentMode,CPUStartQPCTimeInMs,MsBetweenPresents" }; double t = 50000; for (int i = 0; i < 2000; i++) { double ms = i is 500 or 900 or 1500 ? 9 : 2; frames.Add(FormattableString.Invariant($"0x1,Flip,{t:0.0000},{ms}")); t += ms; }
        const string Head = "CounterMs,SecondsIn,Us,Kind,Driver,Cpu\n"; // frame 500 begins at 51000, frame 900 at 51807, frame 1500 at 53014
        string report = tmp.Write("details-latencymon-report.txt", "CS2 Benchmark latency report\r\nCS2 Benchmark has been analyzing your system for  00:00:04  (hh:mm:ss) on all processors."); Assert.Null(DriverDelays.Beside(new[] { report })); tmp.Write("details.csv", string.Join("\n", frames) + "\n");
        string Says(string table) { tmp.Write("details-latencymon-longest.csv", Head + table); return DriverDelays.Beside(new[] { report })!; }
        Assert.Equal("2 of the 3 frames that took twice as long as usual had a long driver routine at the same moment. The longest: 1.0 s after the start, nvlddmkm.sys kept a core busy for 6500 \u00B5s, and the frame of that moment took 9.0 ms instead of 2.0.", Says("51001,1.001,6500,DPC,nvlddmkm.sys,4\n53013.5,3.0135,4000,ISR,ndis.sys,2\n51808,1.808,300,DPC,storport.sys,1\n50100,0.1,250,DPC,x.sys,1\n"));
        Assert.Equal("None of the 3 frames that took twice as long as usual was held up by a long driver routine, so look for another reason.", Says("50100,0.1,250,DPC,x.sys,1\n51808,1.808,300,DPC,storport.sys,1\n"));
        Assert.Null(DriverDelays.Beside(new[] { tmp.Write("latencymon-report.txt", "LatencyMon has been analyzing your system for  00:00:04") })); Assert.Equal("No frame of the latency run took twice as long as usual.", DriverDelays.Say(new List<SlowFrame>()));
    }

    static KeyValuePair<string, string>[] Cells(params (string, string)[] cells) => cells.Select(c => new KeyValuePair<string, string>(c.Item1, c.Item2)).ToArray();

    static readonly CsvTable Sets = CsvTable.Parse("""
        "Label","Date","Resolution","Game","AvgFps","Low1","LongestMs","Over5ms","LatencyMs"
        "old","2026-01-01T10:00:00","1280x720","1","100","50","10","0","2"
        "old","2026-01-01T10:05:00","1280x720","1","110","52","20","0","2"
        "new","2026-01-02T10:00:00","1280x720","2","125","51","5","3","2"
        "new","2026-01-02T10:05:00","1280x720","2","127","40","6","1","2"
        "one","2026-01-03T10:00:00","1280x720","2","90","50","30","0",""
        """);

    // ---------- files ----------

    [Fact]
    public void Old_rows_and_new_columns_are_kept()
    {
        ResultFile.AddRow(tmp["r.csv"], Cells(("Label", "a"), ("Fps", "1.5"))); ResultFile.AddRow(tmp["r.csv"], Cells(("Label", "b"), ("Fps", "2.5"), ("Extra", "x")));
        CsvTable t = CsvTable.Read(tmp["r.csv"]);
        Assert.Equal((2, "1.5", "", "x"), (t.Rows.Count, t.Rows[0]["Fps"], t.Rows[0]["Extra"], t.Rows[1]["Extra"]));
        Assert.Equal("\"Label\",\"Fps\",\"Extra\"\r\n\"a\",\"1.5\",\r\n\"b\",\"2.5\",\"x\"\r\n", File.ReadAllText(tmp["r.csv"])); // the way PowerShell writes it
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(tmp["r.csv"]).Take(3));
        Assert.False(File.Exists(tmp["r.csv.new"]));
    }

    [Fact]
    public void A_sensor_log_can_be_read_while_another_program_writes_it()
    {
        string file = tmp.Lines("hw.csv", "Date,Time,\"A [W]\",", "25.12.2026,9:0:0.900,99,");
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) Assert.Equal(99, HwLog.Read(file).Values[0][0]);
    }

    [Fact]
    public void Only_views_of_the_results_file_can_be_asked_for() =>
        Assert.Equal(3, Comparison.AllViews.Count(v => { if (Comparison.IsScoreView(v)) return true; Assert.Throws<ArgumentException>(() => Comparison.OfScores(Sets, "old", "new", v)); return false; }));

    [Fact]
    public void A_row_that_a_crash_cut_off_is_not_taken_over()
    {
        ResultFile.AddRow(tmp["r.csv"], Cells(("Label", "a"), ("Run", "1"))); tmp.Write("r.csv.new", "\"Label\",\"Run\"\r\n\"a\",\"1\"\r\n\"b\",\"1\"\r\n\"c\"\r\n\"d\",\"1");
        ResultFile.AddRow(tmp["r.csv"], Cells(("Label", "e"), ("Run", "1"))); Assert.Equal(new[] { "a", "b", "e" }, CsvTable.Read(tmp["r.csv"]).Rows.Select(r => r["Label"]));
    }

    [Fact]
    public void Quotes_commas_and_line_breaks_in_a_cell_survive()
    {
        var t = new CsvTable(); t.Add(Cells(("a,b", "x \"y\""), ("c", "1\r\n2, 3")));
        CsvTable back = CsvTable.Parse(t.ToText());
        Assert.Equal(new[] { "a,b", "c" }, back.Columns); Assert.Equal("x \"y\"", back.Rows[0]["a,b"]); Assert.Equal("1\r\n2, 3", back.Rows[0]["c"]);
    }

    [Fact]
    public void A_file_with_missing_cells_or_nothing_in_it_can_be_read()
    {
        CsvTable t = CsvTable.Parse("#TYPE x\r\nA,B\r\n1\r\n\r\n2,3,4\r\n");
        Assert.Equal(new[] { "1", "2" }, t.Rows.Select(r => r["A"])); Assert.Equal(new[] { "", "3" }, t.Rows.Select(r => r["B"]));
        Assert.Empty(CsvTable.Parse("").Rows); Assert.Empty(CsvTable.ReadIfThere(tmp["none.csv"]).Rows);
    }

    [Fact]
    public void Numbers_have_a_point_on_every_PC()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            FrameStats s = FrameStats.Measure(FrameLog.Window(FrameLog.Read(Recordings.Known(tmp)), 0, 1e9));
            Assert.Contains(new KeyValuePair<string, string>("AvgFps", "909.1"), s.ToCells());
            Assert.Equal("+2.5%", Numbers.ShowPercent(2.51));
            Assert.Contains("0 to 2.", Advice.ForScores(Comparison.OfScores(Sets, "old", "new"), Array.Empty<string>()).Last().Problem);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // ---------- comparison ----------

    [Fact]
    public void Sets_are_compared_by_their_averages()
    {
        var c = Comparison.OfScores(Sets, "old", "new").ToDictionary(v => v.Name);
        Assert.Equal(new[] { "one", "new", "old" }, ResultFile.Labels(Sets));
        ComparedValue fps = c["Average FPS"];
        Assert.Equal((105, 126, 21, 20, "Better", Tone.Win), (fps.Before, fps.After, fps.Difference, fps.Percent, fps.Verdict, fps.Tone));
        Assert.Equal(-63.3, Math.Round(c["Longest frame"].Percent!.Value, 1)); Assert.Equal("Better", c["Longest frame"].Verdict);
        Assert.Equal(("Too close to call", Tone.None), (c["1% low"].Verdict, c["1% low"].Tone));
        Assert.Null(c["Frames over 5 ms"].Percent); Assert.Equal(("Worse", Tone.Loss), (c["Frames over 5 ms"].Verdict, c["Frames over 5 ms"].Tone)); // no percentage from zero
        Assert.Equal((0, "Same"), (c["Latency"].Percent, c["Latency"].Verdict));
    }

    [Fact]
    public void One_run_and_a_missing_number()
    {
        List<ComparedValue> one = Comparison.OfScores(Sets, "old", "one");
        Assert.Equal(("Worse (one run only)", Tone.Loss), (one[0].Verdict, one[0].Tone));
        Assert.DoesNotContain(one, v => v.Name == "Latency");
        Assert.Empty(Comparison.OfScores(Sets, "old", "gone"));
        Assert.NotEmpty(Comparison.OfScores(Sets, "OLD", "New")); // as in PowerShell, capital letters do not matter
    }

    [Fact]
    public void Other_changes_are_named() =>
        Assert.Equal("CS2 version (1, then 2)", Assert.Single(Comparison.OtherChanges(Sets, "old", "new")));

    [Fact]
    public void The_answer_fits_into_one_line()
    {
        Assert.Equal("Average of 2 runs before and 1 after. Use at least 3 runs each for a reliable answer.", Comparison.Note(Sets, "old", "one"));
        Assert.Equal("new is faster: average FPS +20.0%, longest frame \u221263.3%", Comparison.Headline(Comparison.OfScores(Sets, "old", "new"), "new")); Assert.Equal("one is slower: average FPS \u221214.3%, longest frame +100.0%", Comparison.Headline(Comparison.OfScores(Sets, "old", "one"), "one"));
        Assert.Equal("No clear difference", Comparison.Headline(new[] { new ComparedValue("Average FPS", "FPS", 1, 2, Comparison.TooClose) }, "x")); Assert.Equal("x has more slow frames", Comparison.Headline(new[] { new ComparedValue("Frames over 5 ms", "", 0, 2, "Worse") }, "x")); Assert.Null(Comparison.Headline(Array.Empty<ComparedValue>(), "x"));
        ComparedValue Of(string name, string unit, double before, double after, string verdict) => new(name, unit, before, after, verdict); var mixed = new[] { Of("Average FPS", "FPS", 100, 90, "Worse"), Of("CPU time per frame", "ms", 2, 1, "Better"), Of("Longest frame", "ms", 9, 8, "Better"), Of("Latency", "ms", 9, 9.1, Comparison.TooClose) };
        Assert.Equal("x is slower: average FPS \u221210.0%", Comparison.Headline(mixed, "x")); Assert.Equal("Better: CPU time per frame, longest frame.", Comparison.Exceptions(mixed)); Assert.Null(Comparison.Exceptions(mixed.Take(1).ToList()));
        Assert.Equal("x is better: start frame \u221210.0%", Comparison.Headline(new[] { Of("Average FPS", "FPS", 1095, 1093, Comparison.TooClose), Of("Start frame", "ms", 20, 18, "Better") }, "x")); // only a clear FPS value makes a set faster
    }

    /// <summary>Two sets of three equal runs have 20 possible orders, and in two of them the sets do not overlap.</summary>
    [Fact]
    public void How_often_chance_decides_is_said()
    {
        Assert.Equal((10, 5, 3, 126), (Comparison.OneInChance(3, 3), Comparison.OneInChance(3, 2), Comparison.OneInChance(2, 2), Comparison.OneInChance(5, 5))); Assert.Equal(Comparison.OneInChance(2, 7), Comparison.OneInChance(7, 2));
        static string Note(int a, int b) { var t = new CsvTable(); for (int i = 0; i < a + b; i++) t.Add(Cells(("Label", i < a ? "a" : "b"), ("AvgFps", "1"))); return Comparison.Note(t, "a", "b"); }
        Assert.Equal("Average of 3 runs before and 3 after. Even without a real change, about 1 in 10 values would be called better or worse, so look at several together.", Note(3, 3));
        Assert.EndsWith("so look at several together. Use at least 3 runs each for a reliable answer.", Note(3, 2)); Assert.Equal("Average of 5 runs before and 5 after.", Note(5, 5));
    }

    static CsvTable Fps(double[] a, double[] b) { var t = new CsvTable(); foreach ((string label, double[] all) in new[] { ("a", a), ("b", b) }) for (int i = 0; i < all.Length; i++) t.Add(Cells(("Label", label), ("Run", $"{i + 1}"), ("AvgFps", Numbers.Write(all[i])), ("Low1", "300"))); return t; }

    /// <summary>The range was worked out by hand: both sets have a variance of 100, so the error is 8.165, and with 4 degrees of freedom 2.776 of these.</summary>
    [Fact]
    public void A_close_result_says_what_would_settle_it()
    {
        (double from, double to) = Certainty.Between(new double[] { 990, 1000, 1010 }, new double[] { 1000, 1010, 1020 })!.Value; Assert.Equal((-12.67, 32.67), (Math.Round(from, 2), Math.Round(to, 2))); Assert.Null(Certainty.Between(new double[] { 1 }, new double[] { 1, 2 }));
        static Suggestion? Of(double[] a, double[] b) => Certainty.OfClose(Fps(a, b), "a", "b");
        Suggestion few = Of(new double[] { 980, 1000, 1020 }, new double[] { 1010, 1030, 1050 })!; Assert.StartsWith("No clear difference: the real change of the average FPS is between \u22121.5% and +7.5%", few.Problem); Assert.Equal("About 8 runs of each set would settle it. You have 3.", few.Todo);
        Assert.StartsWith("Nobody would notice so little", Of(new double[] { 999, 1000, 1001 }, new double[] { 999, 1001, 1002 })!.Todo); Assert.Contains("More runs alone would take over 30 of each.", Of(new double[] { 900, 1000, 1100 }, new double[] { 910, 1000, 1100 })!.Todo);
        Suggestion real = Of(new double[] { 1000, 1001, 1002, 1003, 1060 }.Take(4).Append(1012).ToArray(), new double[] { 1011, 1040, 1041, 1042, 1043 })!; Assert.StartsWith("The single runs overlap, but the averages do differ", real.Problem); Assert.StartsWith("The change is probably real. Keep it", real.Todo);
        Assert.Null(Of(new double[] { 1000, 1001, 1002 }, new double[] { 1100, 1101, 1102 })); Assert.Null(Of(new double[] { 1000, 1010 }, new double[] { 1005, 1006, 1007 })); // clear, and too few to know
        ComparedValue close = new("Average FPS", "FPS", 1000, 1030, Comparison.TooClose); Assert.Equal(few, Assert.Single(Advice.ForSets(new[] { close }, Array.Empty<string>(), null, few))); Assert.DoesNotContain(few, Advice.ForSets(new[] { close, new("Latency", "ms", 2, 3, "Worse") }, Array.Empty<string>(), null, few));
    }

    [Fact]
    public void A_clear_change_that_nobody_notices_is_called_tiny()
    {
        ComparedValue Of(string unit, double before, double after, string verdict) => new("x", unit, before, after, verdict); Assert.Equal("Better, but tiny", Of("FPS", 1000, 1003, "Better").Shown); Assert.Equal("Better", Of("FPS", 1000, 1020, "Better").Shown);
        Assert.Equal((Comparison.TooClose, "Worse", "Better"), (Of("FPS", 1000, 1003, Comparison.TooClose).Shown, Of("", 100, 101, "Worse").Shown, Of("%", 98, 99, "Better").Shown)); Assert.Equal("Better", Of("FPS", 1000, 1003, "Better").Verdict); // the verdict itself is the one of the PowerShell version
        Assert.StartsWith("Every clear change is under 2%", Comparison.AllTiny(new[] { Of("FPS", 1000, 1003, "Better"), Of("ms", 1, 2, Comparison.TooClose) })); Assert.Null(Comparison.AllTiny(new[] { Of("FPS", 1000, 1003, "Better"), Of("ms", 1, 2, "Worse") })); Assert.Null(Comparison.AllTiny(new[] { Of("ms", 1, 2, Comparison.TooClose) }));
    }

    [Fact]
    public void The_answer_without_a_run_that_stands_out_is_said()
    {
        Assert.Equal("Without it the answer for the average FPS would be \"Better\" (+5.0%) instead of \"Too close to call\".", Comparison.WithoutOdd(Fps(new double[] { 1000, 1000, 1200 }, new double[] { 1050, 1050, 1050 }), "a", "b"));
        Assert.Equal("Without it the answer for the average FPS stays the same.", Comparison.WithoutOdd(Fps(new double[] { 1000, 1000, 900 }, new double[] { 1050, 1050, 1050 }), "a", "b")); Assert.Null(Comparison.WithoutOdd(Fps(new double[] { 1000, 1001, 1002 }, new double[] { 1050, 1050, 1050 }), "a", "b"));
        Assert.Null(PcState.Missing("a", new PcState(), "b", new PcState())); Assert.StartsWith("The settings of Windows and CS2 were not saved with a and b,", PcState.Missing("a", null, "b", null));
    }

    /// <summary>A loss is explained by what the sensor log shows after the change and did not show before it.</summary>
    [Fact]
    public void The_sensor_log_explains_a_loss()
    {
        static CsvTable Log(string sensor, string unit, double average, double max, string program = "cs2-sensors") { var t = new CsvTable(); foreach ((string s, string u, double a, double m) in new[] { ("Fan", "RPM", 900, 900), (sensor, unit, average, max) }) t.Add(Cells(("Device", "d"), ("Sensor", s), ("Unit", u), ("Min", "0"), ("Average", Numbers.Write(a)), ("Max", Numbers.Write(m)), ("Program", program))); return t; }
        var worse = new ComparedValue[] { new("Average FPS", "FPS", 100, 90, "Worse"), new("GPU time per frame", "ms", 1, 2, "Worse") }; string? Why(CsvTable a, CsvTable b, ComparedValue[]? rows = null) => Causes.Of(rows ?? worse, a, b)?.Problem;
        CsvTable cool = Log("GPU Temperature", "\u00B0C", 60, 65), hot = Log("GPU Temperature", "\u00B0C", 80, 86); Assert.StartsWith("Heat is a likely reason. In the sensor run of the newer set, GPU Temperature: reached 86 \u00B0C", Why(cool, hot)); Assert.Contains("fan curve of the graphics card", Causes.Of(worse, cool, hot)!.Todo);
        Assert.Null(Why(hot, hot)); Assert.Null(Why(hot, cool)); Assert.Null(Why(new(), hot)); Assert.Null(Why(cool, hot, new[] { new ComparedValue("Average FPS", "FPS", 90, 100, "Better") })); Assert.Null(Why(Log("GPU Temperature", "\u00B0C", 60, 65, "HWiNFO64"), hot));
        Assert.Null(Why(Log("Drive Temperature", "\u00B0C", 50, 50), Log("Drive Temperature", "\u00B0C", 75, 80)));
        Assert.Contains("held back by it for 40 % of the time, before for 2 %", Why(Log("Performance Limit - Power", "% of the time", 2, 100), Log("Performance Limit - Power", "% of the time", 40, 100))); Assert.Null(Why(Log("Performance Limit - Power", "% of the time", 38, 100), Log("Performance Limit - Power", "% of the time", 40, 100)));
        Assert.Contains("used 99 % of the power", Why(Log("CPU PPT Limit", "%", 80, 90), Log("CPU PPT Limit", "%", 99, 100))); Assert.StartsWith("Heat", Why(Log("Performance Limit - Thermal", "% of the time", 1, 100), Log("Performance Limit - Thermal", "% of the time", 20, 100)));
        CsvTable fast = Log("GPU Clock", "MHz", 2800, 2900), slow = Log("GPU Clock", "MHz", 2600, 2900); Assert.Contains("2600 instead of 2800 MHz", Why(fast, slow)); Assert.Null(Why(fast, slow, worse.Take(1).ToArray())); // a card with little to do lowers its clock too
        var reason = new Suggestion("p", "t"); Assert.Equal(1, Advice.ForSets(worse, new[] { "driver (1, then 2)" }, reason, null).IndexOf(reason)); Assert.Equal(0, Advice.ForSets(worse, Array.Empty<string>(), reason, null).IndexOf(reason));
    }

    static string? Odd(params double[] fps) => RunCheck.Odd(fps.Select((f, i) => { var t = new CsvTable(); return t.Add(Cells(("Label", "a"), ("Run", $"{i + 1}"), ("AvgFps", Numbers.Write(f)), ("Low1", "300"))); }).ToList());

    [Fact]
    public void A_run_that_stands_out_is_named()
    {
        Assert.StartsWith("Run 2 of a stands out: its average FPS is 10.0% below the others.", Odd(1000, 900, 1000)); Assert.Contains("Run 3 of a stands out: its average FPS is 5.0% above", Odd(1000, 1002, 1051));
        Assert.Null(Odd(1090.3, 1090.1, 1086.1)); // three real runs with nothing changed
        Assert.Null(Odd(1000, 980, 950)); Assert.Null(Odd(1000, 900)); Assert.Null(Odd(1000, 0, 1000)); // all of them differ, nobody knows which one is wrong, and a missing number
        var low = new CsvTable(); foreach (string x in new[] { "300", "301", "250" }) low.Add(Cells(("Label", "a"), ("Run", x), ("AvgFps", "1000"), ("Low1", x))); Assert.StartsWith("Run 250 of a stands out: its 1% low is 16.8% below", RunCheck.Odd(low.Rows));
    }

    [Fact]
    public void Runs_can_be_pasted_into_a_spreadsheet_of_every_country()
    {
        CultureInfo before = CultureInfo.CurrentCulture; CsvTable t = CsvTable.Parse("\"Label\",\"AvgFps\",\"Driver\",\"Date\"\n\"a\tb\",\"-1.5\",\"591.86\",\"2026-01-01T10:00:00\"\n\"c\",\"2\",,");
        try { CultureInfo.CurrentCulture = new CultureInfo("de-DE"); Assert.Equal("Label\tAvgFps\tDriver\tDate\r\na b\t-1,5\t591.86\t2026-01-01T10:00:00\r\n", t.ToTabs(t.Rows.Take(1))); CultureInfo.CurrentCulture = new CultureInfo("en-US"); Assert.Contains("\t-1.5\t", t.ToTabs(t.Rows)); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void What_changed_on_the_PC_is_named()
    {
        PcState Of(string plan, string video) { var s = new PcState(); s.Add("power plan", plan); s.Add("BIOS", " "); s.AddVideoSettings(video); return s; }
        PcState old = Of("Balanced", "\"setting.msaa_samples\" \"4\"\n\"setting.defaultres\" \"1280\"\n\"setting.something_new\" \"1\""), now = Of("High performance", "\"setting.msaa_samples\"\t\t\"8\"\n\"setting.defaultres\" \"1920\"\n\"setting.mat_vsync\" \"1\"");
        Directory.CreateDirectory(tmp["a"]); Directory.CreateDirectory(tmp["b"]); old.Save(tmp["a"]); now.Save(tmp["b"]); now.Save(tmp["b"]);
        Assert.Equal(new[] { "power plan", "MSAA", "CS2 setting something_new" }, PcState.Read(tmp["a"])!.Values.Select(v => v.Key));
        Assert.Equal(new[] { "power plan (Balanced, then High performance)", "MSAA (4, then 8)" }, PcState.Changes(PcState.Read(tmp["a"]), PcState.Read(tmp["b"]))); // what is known of only one set says nothing
        Assert.Empty(PcState.Changes(old, null)); Assert.Empty(PcState.Changes(old, old)); tmp.Write(@"a/pc.json", "{ \"power"); Assert.Null(PcState.Read(tmp["a"])); Assert.Null(PcState.Read(tmp["none"]));
    }

    [Fact]
    public void Values_have_as_many_digits_as_somebody_can_use() =>
        Assert.Equal("1,211.7|0.769|2.470|71.27|5,180|0.000|\u221259.1|+0.037|0", string.Join("|", Numbers.ShowValue(1211.733, "FPS"), Numbers.ShowValue(0.7694, "ms"), Numbers.ShowValue(2.47, "ms"), Numbers.ShowValue(71.271, "W"), Numbers.ShowValue(5180.4, "MHz"), Numbers.ShowValue(0, "ms"), Numbers.ShowDifference(-59.133, 1200, "FPS"), Numbers.ShowDifference(0.0371, 0.8, "ms"), Numbers.ShowDifference(0, 5, "ms")));

    [Fact]
    public void The_newest_result()
    {
        NewestScore n = ResultFile.Newest(new Dictionary<string, CsvTable> { ["Dust2"] = Sets, ["Demo"] = new() })!;
        Assert.Equal(new NewestScore("Dust2", "one", 1, 90, 50, null, null), n);
        Assert.Null(ResultFile.Newest(new Dictionary<string, CsvTable> { ["Demo"] = new() }));
    }

    [Theory]
    [InlineData("baseline,b,a", "baseline>b")]
    [InlineData("b,a,Baseline", "Baseline>b")]
    [InlineData("b,a", "a>b")]
    [InlineData("a", "a>a")]
    public void The_baseline_is_always_before(string names, string expected)
    {
        (string before, string after) = Comparison.DefaultPair(names.Split(','))!.Value;
        Assert.Equal(expected, $"{before}>{after}");
    }

    [Fact]
    public void There_is_no_pair_without_sets() => Assert.Null(Comparison.DefaultPair(Array.Empty<string>()));

    [Fact]
    public void Bars_ignore_small_counts_and_chance()
    {
        ComparedValue Bar(double percent, string unit, string verdict) => new("x", unit, 100, 100 + percent, verdict);
        ComparedValue[] bars = { Bar(-8, "FPS", "Worse"), Bar(-100, "", "Better"), Bar(-30, "ms", Comparison.TooClose) };
        Assert.Equal(8, Comparison.BarScale(bars)); Assert.Equal(100, Comparison.BarScale(bars.Skip(1).ToArray())); Assert.Equal(1, Comparison.BarScale(new[] { Bar(0.2, "V", "") })); Assert.Equal(1, Comparison.BarScale(Array.Empty<ComparedValue>()));
        Assert.Equal((0.25, 1), (Comparison.BarShare(-2, 8), Comparison.BarShare(-30, 8)));
        Assert.Equal("+2.5%|\u221230.7%|0.0%|+1,235%|> 9,999%", string.Join("|", new[] { 2.51, -30.68, 0, 1234.6, 74900 }.Select(Numbers.ShowPercent)));
    }

    // ---------- suggestions ----------

    [Fact]
    public void Other_changes_come_first_and_chance_gives_no_advice()
    {
        List<ComparedValue> view = Comparison.OfScores(Sets, "old", "new", "Latency");
        Assert.Equal("Latency, Longest frame, Frames over 5 ms", string.Join(", ", view.Select(v => v.Name)));
        List<Suggestion> tip = Advice.ForScores(view, new[] { "driver (1, then 2)" });
        Assert.Equal(new[] { "The driver (1, then 2) changed too.", "More stutter. Frames over 5 ms: 0 to 2." }, tip.Select(t => t.Problem));
        Assert.StartsWith("If this is what you changed on purpose", tip[0].Todo); Assert.StartsWith("Repeat the older set", Advice.ForScores(view, new[] { "a", "b" })[0].Todo);
        Assert.Equal("No clear difference between the two sets.", Advice.ForScores(new[] { new ComparedValue("Latency", "ms", 2, 2.1, Comparison.TooClose) }, new[] { "x" })[0].Problem);
        Assert.Empty(Advice.ForScores(Array.Empty<ComparedValue>(), new[] { "x" }));
    }

    /// <summary>The FPS of single runs differ less than their times of the CPU and the GPU, so often only the FPS are clearly worse.</summary>
    [Fact]
    public void A_loss_of_FPS_is_never_called_good_or_unclear()
    {
        ComparedValue[] worse = { new("Average FPS", "FPS", 1091, 1010, "Worse"), new("1% low", "FPS", 356, 331, "Worse"), new("CPU time per frame", "ms", 0.8, 0.9, Comparison.TooClose) }; var better = new ComparedValue("Longest frame", "ms", 9.2, 8.2, "Better");
        foreach (ComparedValue[] rows in new[] { worse, worse.Append(better).ToArray() }) Assert.Equal(new Suggestion("Worse. Average FPS: 1091 to 1010 FPS.", "Undo this change, or repeat both sets to be sure."), Assert.Single(Advice.ForScores(rows, Array.Empty<string>())));
        Assert.Equal("Keep this change.", Assert.Single(Advice.ForScores(new[] { worse[2], better }, Array.Empty<string>())).Todo);
    }

    // ---------- HWiNFO64 and LatencyMon ----------

    const string SummaryHead = "\"Device\",\"Sensor\",\"Unit\",\"Min\",\"Average\",\"Max\",\"Readings\",\"Column\"\n";

    [Fact]
    public void Sensors_with_the_same_name_are_matched_by_their_order()
    {
        CsvTable a = CsvTable.Parse(SummaryHead + "\"GPU\",\"GPU Power\",\"W\",\"1\",\"100\",\"9\",\"5\",\"0\"\n\"GPU\",\"Out\",\"W\",\"1\",\"10\",\"9\",\"5\",\"1\"\n\"GPU\",\"Out\",\"W\",\"1\",\"20\",\"9\",\"5\",\"2\"\n\"GPU\",\"Gone\",\"W\",\"1\",\"20\",\"9\",\"5\",\"3\"\n");
        CsvTable b = CsvTable.Parse(SummaryHead + "\"GPU\",\"Out\",\"W\",\"1\",\"11\",\"9\",\"5\",\"0\"\n\"GPU\",\"GPU Power\",\"W\",\"1\",\"90\",\"9\",\"5\",\"1\"\n\"GPU\",\"Out\",\"W\",\"1\",\"10\",\"9\",\"5\",\"2\"\n");
        Assert.Equal("GPU Power -10 True, Out 10 False, Out -50 False", string.Join(", ", Comparison.OfSensors(a, b).Select(v => $"{v.Name} {v.Percent} {v.Main}")));
    }

    [Fact]
    public void A_sleeping_core_is_not_stretching()
    {
        var text = new List<string> { "Date,Time,\"Core 0 Clock [MHz]\",\"Core 1 Clock [MHz]\",\"Core Clocks (avg) [MHz]\",\"Core 0 T0 Effective Clock [MHz]\",\"Core 0 T1 Effective Clock [MHz]\",\"Core 1 T0 Effective Clock [MHz]\",\"Core 0 T0 C0 Residency [%]\",\"Core 0 T1 C0 Residency [%]\",\"Core 1 T0 C0 Residency [%]\"," };
        for (int i = 0; i < 20; i++) text.Add($"25.12.2026,9:0:{i}.000,5000,5000,5000,2500,50,4500,50,1,100,");
        List<CoreSpeed> speed = CoreSpeed.From(HwLog.Read(tmp.Lines("core.csv", text.ToArray())));
        Assert.Equal("Core 0 100, Core 1 90", string.Join(", ", speed.Select(s => $"{s.Core} {s.Percent}")));
        Assert.Equal("1 of 2 cores are stretching. Core 1 reaches only 90.0 % of its reported clock.", Advice.ForStretching(speed)[0].Problem);
        Assert.StartsWith("No clock stretching", Advice.ForStretching(speed.Take(1).ToList())[0].Problem);
        Assert.Empty(Advice.ForStretching(Array.Empty<CoreSpeed>()));
        Assert.Equal(("Core 0, clock really reached", "Same"), (CoreSpeed.Compare(speed, speed)[0].Name, CoreSpeed.Compare(speed, speed)[0].Verdict));
    }

    /// <summary>Core 1 stretches only in the second half, which its average hides. One line that is far off is no stretching.</summary>
    [Fact]
    public void Stretching_is_shown_over_time()
    {
        var text = new List<string> { "Date,Time,\"Core 0 Clock [MHz]\",\"Core 1 Clock [MHz]\",\"Core 0 T0 Effective Clock [MHz]\",\"Core 1 T0 Effective Clock [MHz]\",\"Core 0 T0 C0 Residency [%]\",\"Core 1 T0 C0 Residency [%]\"," };
        for (int i = 0; i < 40; i++) text.Add($"25.12.2026,9:0:{i}.000,5000,5000,{(i == 7 ? 1000 : 2500)},{(i < 20 ? 5000 : 4500)},{(i == 30 ? 1 : 50)},100,"); text.Add(",,CPU,CPU,CPU,CPU,CPU,CPU,");
        List<CoreSpeed.Course> all = CoreSpeed.Courses(HwLog.Read(tmp.Lines("core.csv", text.ToArray()))); Assert.Equal(new[] { ("Core 0, clock really reached", "CPU"), ("Core 1, clock really reached", "CPU") }, all.Select(c => (c.Name, c.Device)));
        Assert.True(double.IsNaN(all[0].Percent[30])); Assert.All(all[0].Percent.Where(v => !double.IsNaN(v)), v => Assert.Equal(100, v)); Assert.All(all[1].Percent.Take(20), v => Assert.Equal(100, v)); Assert.All(all[1].Percent.Skip(20), v => Assert.Equal(90, v));
    }

    [Theory]
    [InlineData("CPU (Tctl/Tdie)", "\u00B0C", 60, 80, 95.2, "reached 95.2 \u00B0C", false)]
    [InlineData("CPU (Tctl/Tdie)", "\u00B0C", 60, 80, 89, null, false)]
    [InlineData("P-core 0 Distance to TjMax", "\u00B0C", 1, 20, 95, "the processor was at its own", true)]
    [InlineData("P-core 0 Distance to TjMax", "\u00B0C", 12, 20, 95, null, false)]
    [InlineData("GPU Temperature", "\u00B0C", 40, 60, 84, "reached 84 \u00B0C", false)]
    [InlineData("GPU Hot Spot Temperature", "\u00B0C", 40, 60, 95, null, false)]
    [InlineData("GPU Memory Junction Temperature", "\u00B0C", 40, 60, 104, "reached 104 \u00B0C", false)]
    [InlineData("Core Thermal Throttling", "% of the time", 0, 2.5, 100, "slowed down because of heat for 2.5 %", false)]
    [InlineData("Core Thermal Throttling", "% of the time", 0, 0, 0, null, false)]
    [InlineData("Performance Limit - Power", "% of the time", 0, 100, 100, null, false)]
    [InlineData("CPU Package Power", "W", 60, 120, 200, null, false)]
    [InlineData("Something new", "\u00B0C", 60, 120, 200, null, false)]
    public void A_value_near_its_limit_is_named(string name, string unit, double min, double average, double max, string? why, bool low)
    {
        SensorLimits? found = SensorLimits.Of(name, unit, min, average, max); Assert.Equal((why != null, low), (found != null, found?.Low ?? false)); if (why != null) Assert.StartsWith(why, found!.Why); Assert.Null(SensorLimits.Of(name, unit, null, null, null));
    }

    /// <summary>The summaries from before there was our own program do not say who made the log. All of them are from HWiNFO64.</summary>
    [Fact]
    public void A_summary_says_which_program_made_the_log()
    {
        var text = new List<string> { "Date,Time,\"GPU Power [W]\"," }; for (int i = 0; i < 20; i++) text.Add($"25.12.2026,9:0:1.{i * 50:000},100,"); File.WriteAllLines(tmp["hw-full.csv"], text); var at = new DateTime(2026, 12, 25, 9, 0, 1); CsvTable Saved() => CsvTable.Read(tmp["hw-summary.csv"]);
        HwSummary h = HwSummary.Save(tmp["hw"], at, at.AddSeconds(1)); Assert.False(Saved().HasColumn("Program")); Assert.Equal("HWiNFO64", HwSummary.ProgramOf(Saved())); Assert.StartsWith("HWiNFO64 logged 1 values", h.Lines().First());
        foreach (string program in new[] { HwSummary.HwInfo, HwSummary.Own }) { h = HwSummary.Save(tmp["hw"], at, at.AddSeconds(1), program); Assert.Equal(program, Saved().Rows[0]["Program"]); Assert.Equal(program, HwSummary.ProgramOf(Saved())); Assert.StartsWith($"{program} logged 1 values", h.Lines().First()); }
        Assert.Equal("HWiNFO64", HwSummary.ProgramOf(new CsvTable())); Assert.StartsWith("cs2-sensors logged only 0 lines", Assert.Throws<InvalidDataException>(() => HwSummary.Save(tmp["hw"], at.AddHours(1), at.AddHours(2), HwSummary.Own)).Message); Assert.StartsWith("cs2-sensors only logged 1 of 100 s", Assert.Throws<InvalidDataException>(() => HwSummary.Save(tmp["hw"], at, at.AddSeconds(100), HwSummary.Own)).Message);
    }

    /// <summary>The two programs do not call the devices the same.</summary>
    [Fact]
    public void Logs_of_two_programs_are_matched_by_the_names_of_their_values()
    {
        static CsvTable Table(string program, params (string Device, string Sensor, string Unit, int Average)[] rows) { var t = new CsvTable(); foreach (var r in rows) t.Add(Cells(("Device", r.Device), ("Sensor", r.Sensor), ("Unit", r.Unit), ("Average", $"{r.Average}"), ("Program", program))); return t; }
        (string, string, string, int)[] theirs = { ("dGPU [#0]: Card: Maker", "GPU Power", "W", 100), ("dGPU [#0]: Card: Maker", "GPU Fan1", "RPM", 1000), ("dGPU [#0]: Card: Maker", "GPU Fan1", "%", 50), ("DIMM 1", "SPD Hub Temperature", "\u00B0C", 40), ("DIMM 2", "SPD Hub Temperature", "\u00B0C", 50) }, ours = { ("Memory 2", "SPD Hub Temperature", "\u00B0C", 50), ("Memory 1", "SPD Hub Temperature", "\u00B0C", 40), ("GPU: Card", "GPU Fan1", "%", 55), ("GPU: Card", "GPU Fan1", "RPM", 1100), ("GPU: Card", "GPU Power", "W", 90) };
        static string Show(IEnumerable<ComparedValue> all) => string.Join(", ", all.Select(v => $"{v.Name} {v.Unit} {v.Difference} {v.Main}")); Assert.Equal("GPU Power W -10 True, GPU Fan1 RPM 100 False, GPU Fan1 % 5 False", Show(Comparison.OfSensors(Table("HWiNFO64", theirs), Table("cs2-sensors", ours)))); // nothing says which of the memory modules belong together
        Assert.Empty(Comparison.OfSensors(Table("", theirs), Table("HWiNFO64", ours))); Assert.Equal(5, Comparison.OfSensors(Table("cs2-sensors", ours), Table("cs2-sensors", ours)).Count);
    }

    [Fact]
    public void Core_stretching_is_not_judged_between_two_programs()
    {
        Assert.Equal("", HwSummary.Mixed("HWiNFO64", "HWiNFO64")); Assert.Equal("", HwSummary.Mixed("cs2-sensors", "cs2-sensors")); const string Why = "the values are of the same kind, but HWiNFO64 reads the time awake and the effective clock only at moments, while cs2-sensors counts them over the whole time, so core stretching cannot be compared.";
        Assert.Equal($"HWiNFO64 logged before and cs2-sensors after: {Why}", HwSummary.Mixed("HWiNFO64", "cs2-sensors")); Assert.Equal($"cs2-sensors logged before and HWiNFO64 after: {Why}", HwSummary.Mixed("cs2-sensors", "HWiNFO64"));
        CoreSpeed[] before = { new("Core 0", 90, 5000, 4500, 100) }, after = { new("Core 0", 99, 5000, 4950, 100) }; Assert.Equal("Better", CoreSpeed.Compare(before, after)[0].Verdict); Assert.Equal(("", 90, 99), (CoreSpeed.Compare(before, after, false)[0].Verdict, CoreSpeed.Compare(before, after, false)[0].Before, CoreSpeed.Compare(before, after, false)[0].After));
        ComparedValue Slower(string name) => new(name, "ms", 1, 2, "Worse"); foreach (var rows in new[] { new[] { Slower("GPU time per frame") }, new[] { Slower("CPU time per frame"), Slower("GPU time per frame") } }) Assert.EndsWith($"under {Comparison.SensorView}.", Advice.ForScores(rows, Array.Empty<string>())[0].Todo); Assert.Contains(Comparison.SensorView, Comparison.AllViews); // the advice names the view as it is called
    }

    const string Report = "LatencyMon has been analyzing your system for  00:01:40  (hh:mm:ss) on all processors.\r\nHighest DPC routine execution time (\u00B5s):              612.5\r\nDriver with highest DPC routine execution time:       nvlddmkm.sys - x\r\nDriver with highest DPC total execution time:         dxgkrnl.sys - x\r\nTotal time spent in DPCs (%)                          1.36\r\n"
        + "CPU 0 DPC total execution time (s):                   0.1\r\nCPU 1 DPC total execution time (s):                   9.8\r\nCPU 2 DPC total execution time (s):                   0.1\r\nCPU 3 DPC total execution time (s):                   0.0\r\nTotal number of hard pagefaults                       37\r\n";

    /// <summary>Results from before there was a choice do not say which program played the demo.</summary>
    [Fact]
    public void Another_demo_player_is_named_as_a_change()
    {
        CsvTable table = CsvTable.Parse("Label,Run,AvgFps,Playback\r\nold,1,300,\r\nsame,1,301,CS Demo Manager\r\nnew,1,380,cs2-demo\r\n");
        Assert.Empty(Comparison.OtherChanges(table, "old", "same")); Assert.Equal("demo player (CS Demo Manager, then cs2-demo)", Assert.Single(Comparison.OtherChanges(table, "old", "new")));
    }

    /// <summary>All sensors were stuck for most of the time. The first and the last line alone would look as if everything was there.</summary>
    [Fact]
    public void A_sensor_log_with_a_hole_is_not_used()
    {
        var at = new DateTime(2026, 12, 25, 9, 0, 0); string Log(Func<int, bool> there) => "Date,Time,\"A [W]\",\r\n" + string.Concat(Enumerable.Range(0, 240).Where(there).Select(i => $"{at.AddMilliseconds(250 * i):d.M.yyyy,H:mm:ss.fff},5,\r\n")) + ",,CPU,\r\n";
        File.WriteAllText(tmp["hw-full.csv"], Log(i => i is < 20 or >= 220)); Assert.Contains("only logged 10 of 60 s", Assert.Throws<InvalidDataException>(() => HwSummary.Save(tmp["hw"], at, at.AddSeconds(60))).Message);
        File.WriteAllText(tmp["hw-full.csv"], Log(i => i % 40 != 7)); HwSummary h = HwSummary.Save(tmp["hw"], at, at.AddSeconds(60)); Assert.Equal((234, 6), (h.Readings, h.Missing)); Assert.EndsWith("every 250 ms. 6 lines are missing, because reading took too long", h.Lines().First()); // single lines may be missing
    }

    /// <summary>On a CPU with two kinds of cores the log has numbers for some CPUs only, and they are the numbers of cores.</summary>
    [Fact]
    public void A_CPU_is_only_called_free_when_the_usage_of_all_is_known()
    {
        DpcReport r = DpcReport.Parse(Report); Assert.DoesNotContain(Advice.ForDpcs(r, r, new Dictionary<int, double> { [2] = 1 }), s => s.Todo.Contains("least busy"));
    }

    [Fact]
    public void The_DPC_report_is_read()
    {
        DpcReport r = DpcReport.Parse(Report);
        Assert.Equal((100, 612.5, "nvlddmkm.sys", 1.36, 37, 1), (r.Seconds, r.LongestDpc, r.LongestDriver, r.TotalDpc, r.Faults, r.TopCpu));
        Assert.Equal(98, r.TopShare, 6); Assert.Equal(9.8, r.TopLoad, 6);
        List<Suggestion> tip = Advice.ForDpcs(r, r, new Dictionary<int, double> { [0] = 1, [1] = 50, [2] = 20, [3] = 60 });
        Assert.Equal(2, tip.Count); Assert.Contains("graphics card to CPU 2, the least busy core", tip[1].Todo); // not to CPU 0 and not to a busy core
        Assert.Equal("network adapter|USB controller|", string.Join("|", new[] { "NDIS.sys", "USBXHCI.SYS", "other.sys" }.Select(Advice.DeviceOf)));
        DpcReport nothing = DpcReport.Parse("");
        Assert.Equal((0, null, null), (nothing.Seconds, nothing.TopCpu, nothing.LongestDpc)); Assert.Single(Advice.ForDpcs(nothing, nothing, null));
    }

    static readonly string OwnReport = "CS2 Benchmark latency report\r\n" + Report.Replace("LatencyMon has", "CS2 Benchmark has");

    /// <summary>LatencyMon misses DPCs, so against it our own program always seems to have found more.</summary>
    [Fact]
    public void Reports_of_two_programs_are_not_compared()
    {
        DpcReport mon = DpcReport.Parse(Report), own = DpcReport.Parse(OwnReport); Assert.Equal(("LatencyMon", "cs2-latency", 100, 612.5), (mon.Program, own.Program, own.Seconds, own.LongestDpc)); Assert.Equal("LatencyMon", DpcReport.Parse("").Program);
        const string Drivers = "Longest DPC: nvlddmkm.sys, then nvlddmkm.sys. Most DPC time: dxgkrnl.sys, then dxgkrnl.sys.", Why = "and LatencyMon misses many DPCs and ignores interrupts that are sent as messages.";
        Assert.Equal($"The numbers cannot be compared, because LatencyMon measured before and cs2-latency after, {Why} {Drivers}", DpcReport.Note(mon, own)); Assert.Equal($"The numbers cannot be compared, because cs2-latency measured before and LatencyMon after, {Why} {Drivers}", DpcReport.Note(own, mon));
        Assert.Equal($"One LatencyMon run each, so small differences can be chance. {Drivers} The report names only these drivers.", DpcReport.Note(mon, mon)); Assert.Equal($"One cs2-latency run each, so small differences can be chance. {Drivers}", DpcReport.Note(own, own));
        DpcReport less = DpcReport.Parse(Report.Replace("1.36", "0.10")); Assert.Contains(Advice.ForDpcs(less, mon, null), s => s.Problem.StartsWith("Time in DPCs grew")); Assert.DoesNotContain(Advice.ForDpcs(less, own, null), s => s.Problem.StartsWith("Time in DPCs grew"));
        DpcReport none = DpcReport.Parse("CS2 Benchmark latency report\r\n"); Assert.Equal(new Suggestion("The report of cs2-latency has no DPC times, so it says nothing about them.", "Run the test with cs2-latency again."), Assert.Single(Advice.ForDpcs(none, none, null)));
    }

    /// <summary>LatencyMon writes its numbers with the decimal sign of Windows.</summary>
    [Fact]
    public void A_DPC_report_with_decimal_commas_is_read()
    {
        static string All(DpcReport r) => $"{r.LongestDpc}|{r.TotalDpc}|{r.Faults}|{string.Join(" ", r.Cpus.Select(c => c.Seconds))}|{r.TopShare}|{r.LongestDriver}|{r.Seconds}";
        DpcReport point = DpcReport.Parse(Report), comma = DpcReport.Parse(System.Text.RegularExpressions.Regex.Replace(Report, @"(\d)\.(\d)", "$1,$2")); Assert.Equal((612.5, 9.8), (comma.LongestDpc, comma.Cpus[1].Seconds)); Assert.Equal(All(point), All(comma));
    }

    /// <summary>Realtek makes network adapters and sound chips, and the names of both drivers begin with rt.</summary>
    [Fact]
    public void The_driver_of_the_sound_is_no_network_adapter() =>
        Assert.Equal("audio device||network adapter|network adapter", string.Join("|", new[] { "RTKVHD64.sys", "RTCore64.sys", "rt640x64.sys", "rtwlane.sys" }.Select(Advice.DeviceOf))); // the second one belongs to MSI Afterburner

    [Fact]
    public void A_sensor_log_is_cut_to_the_measured_part()
    {
        // a comma in a name, a Yes/No value, a missing value, and one line before and after the measured part
        var text = new List<string> { "Date,Time,\"CPU, all [\u00B0C]\",\"Limit [Yes/No]\",\"Errors []\",", "25.12.2026,9:0:0.900,99,Yes,7," };
        for (int i = 0; i < 20; i++) text.Add($"25.12.2026,9:0:1.{i * 50:000},{40 + i}.5,{(i < 5 ? "Yes" : "No")},{(i == 3 ? "" : i.ToString())},");
        text.AddRange(new[] { "25.12.2026,9:0:3.000,99,Yes,7,", "Date,Time,\"CPU, all\",\"Limit\",\"Errors\",", ",,CPU [#0]: Test,GPU,GPU," });
        File.WriteAllLines(tmp["hw-full.csv"], text, System.Text.Encoding.GetEncoding(1252));
        var at = new DateTime(2026, 12, 25, 9, 0, 1); HwSummary h = HwSummary.Save(tmp["hw"], at, at.AddSeconds(1)); CsvTable t = CsvTable.Read(tmp["hw-summary.csv"]);
        Assert.Equal((20, 3, 50), (h.Readings, h.Sensors, h.IntervalMs));
        CsvTable.Row c = t.Rows[0]; Assert.Equal("CPU [#0]: Test|CPU, all|\u00B0C|40.5|50|59.5", $"{c["Device"]}|{c["Sensor"]}|{c["Unit"]}|{c["Min"]}|{c["Average"]}|{c["Max"]}");
        Assert.Equal(("% of the time", "25"), (t.Rows[1]["Unit"], t.Rows[1]["Average"])); Assert.Equal(("19", "9.842", ""), (t.Rows[2]["Readings"], t.Rows[2]["Average"], t.Rows[2]["Unit"]));
        Assert.Contains("only 0 lines", Assert.Throws<InvalidDataException>(() => HwSummary.Save(tmp["hw"], at.AddHours(1), at.AddHours(2))).Message); Assert.False(File.Exists(tmp["hw.csv"]));
        Assert.Contains("of 100 s of the measured part", Assert.Throws<InvalidDataException>(() => HwSummary.Save(tmp["hw"], at, at.AddSeconds(100))).Message);
    }

    [Fact]
    public void Core_usage_comes_from_the_summary()
    {
        tmp.Write("set/hwinfo-summary.csv", SummaryHead + "\"C\",\"Core 3 Usage\",\"%\",\"1\",\"42.5\",\"9\",\"5\",\"0\"\n\"C\",\"Core Usage\",\"%\",\"1\",\"9\",\"9\",\"5\",\"1\"\n");
        Assert.Equal(new Dictionary<int, double> { [3] = 42.5 }, HwSummary.CoreUsage(tmp["set"])); Assert.Null(HwSummary.CoreUsage(tmp["none"]));
    }

    // ---------- runs ----------

    [Fact]
    public void Runs_know_where_their_recording_is()
    {
        tmp.Write("dust2_results.csv", "Label,Run,Date\nmy test,1,2026-01-01\nmy test,2,2026-01-02\nlater,,2026-02-01\n"); tmp.Write("dust2_my_test/run2.csv", "x");
        List<RunSet> sets = RunCatalog.Load(tmp.Path, TestKind.Dust2);
        Assert.Equal(new[] { "later", "my test" }, sets.Select(s => s.Label)); Assert.Equal(new[] { false, true }, sets[1].Runs.Select(r => r.HasRecording)); Assert.Equal(1, sets[0].Runs[0].Number);
        Assert.Empty(RunCatalog.Load(tmp.Path, TestKind.Demo));
    }
}
