using Cs2Benchmark.Core;
using Xunit;

namespace Cs2Benchmark.Tests;

public class WatchTests
{
    static readonly DemoMatch Match = new() { TickRate = 64, LastTick = 20000, Rounds = new[] { new MatchRound { Number = 1, From = 2000, To = 6000 }, new MatchRound { Number = 2, From = 8000, To = 12000 } } };

    [Fact]
    public void The_clock_follows_jumps_pauses_and_the_speed()
    {
        var c = new DemoClock(64, 20000); Assert.Equal((true, false), (c.Paused, c.Started)); c.Arrive(1000, 10); Assert.Equal((1000, 1064), (c.Tick(10), c.Tick(11)));
        c.Run(0.5, 11); Assert.Equal(1096, c.Tick(12)); c.Pause(true, 12); Assert.Equal(1096, c.Tick(50)); c.Pause(false, 50); Assert.Equal(1128, c.Tick(51)); c.Run(1, 51);
        c.Jump(5000); Assert.True(c.Jumping); Assert.Equal(5000, c.Tick(60)); c.Arrive(5003, 60); Assert.Equal(5067, c.Tick(61)); // loading takes its time
        c.Pause(true, 61); c.Jump(8000); c.Arrive(8000, 70); Assert.True(c.Paused); Assert.Equal(8000, c.Tick(80)); c.Jump(99999); Assert.Equal(20000, c.Tick(80)); c.Pause(false, 80); c.Arrive(19990, 80); Assert.Equal(20000, c.Tick(90)); // the demo stays at its end
    }

    [Fact]
    public void Parts_are_marked_while_the_demo_plays()
    {
        var c = new DemoClips(Match); Assert.True(c.Mark(9000)); Assert.Equal(9000, c.Open); Assert.False(c.Mark(8500)); Assert.Equal(new DemoClip(8500, 9000, "Round 2, 0:07"), Assert.Single(c.All)); // it was jumped back
        c.Mark(3000); c.Mark(3020); Assert.Single(c.All); /* less than a second */ c.Add(Match.Rounds[0], 3); c.Add(Match.Rounds[0], 3); Assert.Equal(new[] { "Round 1, all of it", "Round 2, 0:07" }, c.All.Select(x => x.Name));
        c.Mark(8900); c.Mark(10000); Assert.Equal(new[] { (1808, 6192), (8500, 10000) }, c.Parts()); c.Remove(c.All[0]); Assert.Equal((8500, 10000), Assert.Single(c.Parts())); c.Mark(19000); c.Mark(20000); Assert.Equal(20000 - 80, c.Parts()[1].To);
        Assert.Equal(("Round 1, 0:00", "Round 2, 0:00", "Round 2, 1:02"), (DemoClips.Place(Match, 5), DemoClips.Place(Match, 8000 - 640), DemoClips.Place(Match, 8000 + 62 * 64)));
    }

    [Fact]
    public void Frames_are_read_while_they_are_written()
    {
        var f = new LiveFrames(); Assert.Equal((null, null), f.Read(0)); f.Add("warning: something", 0); f.Add("Application,MsBetweenPresents,MsPCLatency", 0); for (int i = 0; i < 1000; i++) f.Add($"cs2.exe,2,{(i % 2 == 0 ? "NA" : "8")}", 1); f.Add("cs2.exe,2", 1);
        Assert.Equal((500, 8), f.Read(1.5)); for (int i = 0; i < 100; i++) f.Add("cs2.exe,10,20", 2); Assert.Equal((100, 20), f.Read(2)); Assert.Equal((null, null), f.Read(5));
        Assert.Equal(new[] { ("Latency", "8.3 ms"), ("CPU", "41 %"), ("GPU", "-"), ("FPS", "500") }, new LiveReading(8.31, 500.2, 41.2, null).Lines()); Assert.Equal("12 ms", new LiveReading(12.4, null, null, null).Lines().First().Value);
    }

    [Fact]
    public void The_busiest_engine_of_the_card_counts()
    {
        Assert.Equal(70, GpuLoad.Of(new[] { ("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 60.0), ("pid_2_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 10.0), ("pid_1_luid_0x0_0x1_phys_0_eng_1_engtype_Copy", 30.0), ("_Total", 99.0) }));
        Assert.Null(GpuLoad.Of(Array.Empty<(string, double)>())); Assert.Equal(100, GpuLoad.Of(new[] { ("pid_1_luid_a", 80.0), ("pid_2_luid_a", 40.0) }));
    }

    [Fact]
    public void The_choices_are_kept()
    {
        Assert.Equal(new WatchChoice(), WatchChoice.From(null)); var off = new WatchChoice { Overlay = false, Warn = false, Offered = false, Without = "CPU,FPS" }; Assert.Equal(new[] { "Latency", "GPU" }, WatchChoice.Values.Where(off.Shows)); Assert.True(new WatchChoice { Without = "CPU,FPS" }.HasOverlay); Assert.False(new WatchChoice { Without = "Latency,CPU,GPU,FPS" }.HasOverlay); Assert.Equal(off, WatchChoice.From(off.ToMap())); Assert.True(new WatchChoice().Overlay && new WatchChoice().Warn);
    }
}
