using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

public sealed class FrameTests : IDisposable
{
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();


    [Fact]
    public void A_recording_has_the_known_numbers()
    {
        Frame[] all = FrameLog.Read(Recordings.Known(tmp), "TimeInMs"), w = FrameLog.Window(all, 0, 1e9); FrameStats s = FrameStats.Measure(w);
        Assert.Equal(1005, all.Length); // complete lines only
        Assert.Equal(1000, w.Length); // the busiest swap chain only
        Assert.Equal(909.1, s.AvgFps); Assert.Equal(90.9, s.Low1); Assert.Equal(50, s.Low01);
        Assert.Equal(20, s.LongestMs); Assert.Equal(1, s.MedianMs); Assert.Equal(1.09, s.P99Ms);
        Assert.Equal(10, s.Over5ms); Assert.Equal(10, s.Over8ms); Assert.Equal(1, s.SlowPercent);
        Assert.Equal(0.5, s.GpuBusyMs); Assert.Equal(1.1, s.CpuBusyMs); Assert.Equal(0, s.GpuBoundPercent);
        Assert.Equal(4, s.LatencyP99Ms); Assert.Equal(2, s.LatencyMs);
        Assert.Equal("Flip", s.PresentMode); Assert.Equal(100, s.ModePercent);
        Assert.Equal(50, FrameLog.Window(all, 1, 50).Length);
    }

    /// <summary>Both have the same frame times and so the same FPS, lows and deviation. Only the order differs.</summary>
    [Fact]
    public void An_uneven_rhythm_is_measured()
    {
        static FrameStats Of(Func<int, double> ms) => FrameStats.Measure(Enumerable.Range(0, 200).Select(i => new Frame { FrameTime = ms(i), Chain = "1", Mode = "Flip" }).ToArray());
        FrameStats calm = Of(i => i < 100 ? 2 : 4), uneven = Of(i => i % 2 == 0 ? 2 : 4); Assert.Equal((calm.AvgFps, calm.StdDevMs, calm.P99Ms), (uneven.AvgFps, uneven.StdDevMs, uneven.P99Ms)); Assert.Equal((0.01, 2), (calm.ChangeMs, uneven.ChangeMs));
        Assert.Equal("ChangeMs", uneven.ToAllCells().Last().Key); Assert.DoesNotContain(uneven.ToCells(), c => c.Key == "ChangeMs");
    }

    [Fact]
    public void The_time_that_a_recording_still_takes_is_known_from_the_last_one()
    {
        Assert.Equal(2, RecordingPace.Of(240, 100, 1)); Assert.Null(RecordingPace.Of(60, 2, 1)); Assert.Equal("", RecordingPace.Left(null, 100, 1, 0)); Assert.Equal(" About 3 min left, if it is as fast as last time.", RecordingPace.Left(2, 100, 1, 80)); Assert.StartsWith(" Less than a minute", RecordingPace.Left(2, 100, 1, 200)); Assert.Equal(" It takes longer than last time.", RecordingPace.Left(2, 100, 1, 300));
        var s = new AppSettings(); string kind = RecordingPace.KeyOf(new VideoRequest()); s.Paces[kind] = 2.5; Assert.Equal(2.5, AppSettings.Parse(s.ToText()).Paces[kind]);
    }

    [Fact]
    public void A_recording_that_is_too_short_is_refused()
    {
        Frame[] all = FrameLog.Read(Recordings.Known(tmp)), w = FrameLog.Window(all, 0, 1e9);
        Assert.StartsWith("Only 10 frames", Assert.Throws<InvalidDataException>(() => FrameStats.Measure(FrameLog.Window(all, 0, 10))).Message);
        Assert.StartsWith("Only 1.1 of 110 s", Assert.Throws<InvalidDataException>(() => MeasuredPart.CheckCoverage(w, 110)).Message);
        MeasuredPart.CheckCoverage(w, 1);
        Assert.Contains("shorter than 60 s", Assert.Throws<InvalidDataException>(() => MeasuredPart.FromEnd(all, 60, 3)).Message);
    }

    [Fact]
    public void Missing_CPU_times_stay_blank()
    {
        Frame[] w = FrameLog.Window(FrameLog.Read(Recordings.Known(tmp)), 0, 1e9);
        for (int i = 0; i < w.Length; i++) w[i].CpuBusy = double.NaN;
        FrameStats s = FrameStats.Measure(w);
        Assert.Null(s.CpuBusyMs);
        Assert.Contains(new KeyValuePair<string, string>("CpuBusyMs", ""), s.ToCells());
    }

    [Fact]
    public void A_missing_column_is_named()
    {
        string file = Recordings.Known(tmp);
        Assert.Contains("Column Nope is missing", Assert.Throws<InvalidDataException>(() => FrameLog.Read(file, "Nope")).Message);
        Assert.Contains("empty", Assert.Throws<InvalidDataException>(() => FrameLog.Read(tmp.Write("empty.csv", ""), "Nope")).Message);
    }

    [Fact]
    public void A_byte_order_mark_and_the_other_time_column_are_read()
    {
        File.WriteAllText(tmp["bom.csv"], "SwapChainAddress,PresentMode,CPUStartQPCTimeInMs,MsBetweenPresents\r\nA,Flip,5.5,1", new System.Text.UTF8Encoding(true));
        Frame f = Assert.Single(FrameLog.Read(tmp["bom.csv"]));
        Assert.Equal(5.5, f.Time); Assert.True(double.IsNaN(f.CpuBusy)); Assert.Equal("A", f.Chain);
    }

    /// <summary>The fast way of reading numbers must give exactly what the normal one gives.</summary>
    [Fact]
    public void Numbers_are_read_exactly()
    {
        var texts = new List<string> { "0", "-0.5", "1", ".5", "5.", "1e3", "1.5E-3", "123456789.123456", "123456789012345678", "0.00000000000000000000000001", "-", ".", "", "NA", "NaN", "1.2.3", " 7", "+3" };
        var r = new Random(1);
        for (int i = 0; i < 5000; i++) texts.Add((r.NextDouble() * Math.Pow(10, r.Next(-4, 10))).ToString("F" + r.Next(0, 9), Numbers.Invariant));
        tmp.Write("n.csv", "SwapChainAddress,PresentMode,TimeInMs,MsBetweenPresents,MsCPUBusy\n" + string.Join("\n", texts.Select(t => $"A,F,1,1,{t}")) + "\n");
        Frame[] read = FrameLog.Read(tmp["n.csv"]);
        Assert.Equal(texts.Count, read.Length);
        for (int i = 0; i < texts.Count; i++)
        {
            double expected = double.TryParse(texts[i], System.Globalization.NumberStyles.Float, Numbers.Invariant, out double v) ? v : double.NaN;
            Assert.True(expected.Equals(read[i].CpuBusy), $"'{texts[i]}' was read as {read[i].CpuBusy}");
        }
    }

    [Fact]
    public void A_long_recording_is_read_across_the_ends_of_the_buffer()
    {
        Frame[] frames = Recordings.Dust2(3, seconds: 20); Recordings.Save(tmp["long.csv"], frames);
        Assert.True(new FileInfo(tmp["long.csv"]).Length > 2 << 20);
        Frame[] read = FrameLog.Read(tmp["long.csv"]);
        Assert.Equal(frames.Length, read.Length);
        for (int i = 0; i < frames.Length; i++) { Assert.InRange(read[i].Time - frames[i].Time, -0.0001, 0.0001); Assert.InRange(read[i].FrameTime - frames[i].FrameTime, -0.0001, 0.0001); Assert.Same(read[0].Chain, read[i].Chain); }
    }

    // ---------- the measured part ----------

    [Fact]
    public void The_demo_part_is_counted_back_from_the_end()
    {
        Frame[] d = MeasuredPart.FromEnd(FrameLog.Read(Recordings.Known(tmp)), 0.5, 0.1).Cut(FrameLog.Read(Recordings.Known(tmp)));
        Assert.Equal((500, 1000, 446), (d[0].Time, d[^1].Time, d.Length));
    }

    [Fact]
    public void The_start_frame_is_found_within_its_window()
    {
        Frame[] all = FrameLog.Read(Recordings.Known(tmp));
        Assert.Equal(20, MeasuredPart.StartFrame(all, 700).FrameTime);
        Assert.Equal(10, MeasuredPart.StartFrame(all, 300).FrameTime);
        Assert.Throws<InvalidDataException>(() => MeasuredPart.StartFrame(all, 90000));
    }

    static CsvTable.Row RowOf(FrameStats s, params (string, string)[] more)
    {
        var table = new CsvTable();
        return table.Add(s.ToCells().Concat(more.Select(m => new KeyValuePair<string, string>(m.Item1, m.Item2))));
    }

    [Fact]
    public void The_part_of_an_old_Dust2_run_is_found_again()
    {
        Recordings.Save(tmp["run1.csv"], Recordings.Dust2(5)); Frame[] all = FrameLog.Read(tmp["run1.csv"]);
        Frame start = MeasuredPart.StartFrame(all, 5_000_000 + 12000 + 200); MeasuredPart part = MeasuredPart.AfterStartFrame(start);
        CsvTable.Row row = RowOf(FrameStats.Measure(part.Cut(all)), ("StartFrameMs", Numbers.Write(Math.Round(start.FrameTime, 2))));
        Assert.Equal(part, MeasuredPart.Find(tmp["run1.csv"], all, true, row));

        row["Frames"] = "7"; // the results say something else: the same part is the best guess, but it is not certain
        MeasuredPart guess = MeasuredPart.Find(tmp["run1.csv"], all, true, row);
        Assert.False(guess.Certain); Assert.Equal(part.From, guess.From);
        Assert.False(MeasuredPart.Find(tmp["run1.csv"], all, true, new CsvTable.Row()).Certain);
    }

    [Fact]
    public void The_part_of_an_old_demo_run_is_found_again()
    {
        Frame[] all = Recordings.Dust2(6, seconds: 70); MeasuredPart part = MeasuredPart.FromEnd(all, 60, 3);
        CsvTable.Row row = RowOf(FrameStats.Measure(part.Cut(all))); row["Seconds"] = "60";
        Assert.Equal(part, MeasuredPart.Find(tmp["run1.csv"], all, false, row));
        row["Seconds"] = "600"; Assert.False(MeasuredPart.Find(tmp["run1.csv"], all, false, row).Certain); // longer than the recording
    }

    [Fact]
    public void A_saved_part_is_used_only_when_it_fits()
    {
        Frame[] all = Recordings.Dust2(6); MeasuredPart right = MeasuredPart.AfterStartFrame(MeasuredPart.StartFrame(all, 5_012_200));
        CsvTable.Row row = RowOf(FrameStats.Measure(right.Cut(all)), ("StartFrameMs", Numbers.Write(Math.Round(MeasuredPart.StartFrame(all, 5_012_200).FrameTime, 2))));
        var other = new MeasuredPart(all[100].Time, all[900].Time, true); other.Save(tmp["run2.csv"]);
        Assert.Equal(other, MeasuredPart.Find(tmp["run2.csv"], all, true, new CsvTable.Row())); // the results do not say how many frames there are
        Assert.Equal(right, MeasuredPart.Find(tmp["run2.csv"], all, true, row)); // it belongs to another recording
        right.Save(tmp["run2.csv"]); Assert.Equal(right, MeasuredPart.Find(tmp["run2.csv"], all, true, row));
        foreach (string damaged in new[] { "", "{\"From\":", "\0\0\0", "{\"From\":9,\"To\":1}", "{\"From\":1,\"To\":2}" })
        {
            tmp.Write("run2-part.json", damaged);
            Assert.Equal(right, MeasuredPart.Find(tmp["run2.csv"], all, true, row));
        }
    }
}
