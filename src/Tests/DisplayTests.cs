using System.Text.RegularExpressions;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>In which mode CS2 opens, and what the overlay does with what it sees of the window of CS2.</summary>
public class DisplayTests
{
    static string File(int fullscreen, int coop, int border, string line = "\n") => string.Join(line, "\"video.cfg\"", "{", "\t\"Version\"\t\t\"13\"", "\t\"setting.defaultres\"\t\t\"1280\"", "\t\"setting.defaultresheight\"\t\t\"960\"", $"\t\"setting.fullscreen\"\t\t\"{fullscreen}\"",
        $"\t\"setting.coop_fullscreen\"\t\t\"{coop}\"", $"\t\"setting.nowindowborder\"\t\t\"{border}\"", "\t\"setting.fullscreen_min_on_focus_loss\"\t\t\"1\"", "\t\"setting.monitor_index\"\t\t\"1\"", "\t\"setting.msaa_samples\"\t\t\"8\"", "}", "");
    static string Right(string line = "\n") => File(0, 1, 1, line).Replace("\"1280\"", "\"2560\"").Replace("\"960\"", "\"1440\"");
    static string Made(string file) => DisplayMode.FullscreenWindowed(file, 2560, 1440);

    [Theory]
    [InlineData(0, 0, 0, DisplayKind.Windowed)]
    [InlineData(1, 0, 0, DisplayKind.Fullscreen)]
    [InlineData(1, 0, 1, DisplayKind.Fullscreen)]
    [InlineData(0, 1, 1, DisplayKind.FullscreenWindowed)]
    public void Every_mode_becomes_fullscreen_windowed_and_the_rest_keeps_its_bytes(int fullscreen, int coop, int border, DisplayKind kind)
    {
        Assert.Equal(new GameDisplay(kind, 1280, 960, 1), DisplayMode.Of(File(fullscreen, coop, border)));
        foreach (string line in new[] { "\n", "\r\n" }) Assert.Equal(Right(line), Made(File(fullscreen, coop, border, line)));
        Assert.Equal(new GameDisplay(DisplayKind.FullscreenWindowed, 2560, 1440, 1), DisplayMode.Of(Right())); Assert.Equal(Right(), Made(Right()));
    }

    [Fact]
    public void A_missing_line_is_added_and_a_doubled_one_is_made_one()
    {
        string without = File(1, 0, 0).Replace("\t\"setting.coop_fullscreen\"\t\t\"0\"\n", "").Replace("\t\"setting.nowindowborder\"\t\t\"0\"\n", ""), full = Made(without); Assert.Equal(DisplayKind.FullscreenWindowed, DisplayMode.Of(full).Kind); Assert.EndsWith("\"8\"\n\t\"setting.coop_fullscreen\"\t\t\"1\"\n\t\"setting.nowindowborder\"\t\t\"1\"\n}\n", full);
        string twice = File(1, 0, 0).Replace("\t\"setting.msaa", "\t\"setting.fullscreen\"\t\t\"1\"\n\t\"Setting.Defaultres\"\t\t\"800\"\n\t\"setting.msaa"); Assert.Equal(Right(), Made(twice));
        string all = Made("\"video.cfg\"\r\n{\r\n}\r\n"); Assert.Equal(new GameDisplay(DisplayKind.FullscreenWindowed, 2560, 1440, 0), DisplayMode.Of(all)); Assert.Equal(5, Regex.Matches(all, "\r\n\t\"setting").Count); Assert.EndsWith("\r\n}\r\n", all);
        Assert.Equal("\"setting.defaultres\" \"2560\"\n\"setting.defaultresheight\" \"1440\"\n\t\"setting.fullscreen\"\t\t\"0\"\n\t\"setting.coop_fullscreen\"\t\t\"1\"\n\t\"setting.nowindowborder\"\t\t\"1\"\n", Made("\"setting.defaultres\" \"1280\"\n\"setting.defaultresheight\" \"720\"\n")); // no block around it
        Assert.Equal(DisplayKind.FullscreenWindowed, DisplayMode.Of(Made("// \"setting.fullscreen\" \"1\"\n" + File(1, 0, 0))).Kind); Assert.Equal(DisplayKind.FullscreenWindowed, DisplayMode.Of(Made("")).Kind);
        Assert.Equal(new GameDisplay(DisplayKind.Unknown, null, null, 0), DisplayMode.Of("")); Assert.Equal(DisplayKind.Unknown, DisplayMode.Of("saved by CS2").Kind);
    }

    /// <summary>CS2 counts the monitors from the main one. One that is not there any more is as if none was named.</summary>
    [Fact]
    public void Cs2_opens_on_the_monitor_of_its_settings()
    {
        GameDisplay d = DisplayMode.Of(File(1, 0, 0)); Assert.Equal((1, 0, 0), (d.MonitorOf(2), d.MonitorOf(1), DisplayMode.Of(File(1, 0, 0).Replace("monitor_index\"\t\t\"1\"", "monitor_index\"\t\t\"-1\"")).MonitorOf(2)));
    }

    static readonly ScreenArea Main = new(0, 0, 2560, 1440), Second = new(2560, -200, 4480, 880);
    static GameView View(ScreenArea bounds, ScreenArea monitor, bool framed = false, bool minimized = false, bool front = true, bool above = false) => new(bounds, monitor, framed, minimized, front, above);

    [Fact]
    public void A_window_covers_its_monitor_or_not()
    {
        Assert.True(View(Main, Main).CoversMonitor); Assert.True(View(new(-1, -1, 2561, 1441), Main).CoversMonitor); Assert.True(View(Second, Second).CoversMonitor);
        Assert.False(View(new(0, 0, 2560, 1439), Main).CoversMonitor); Assert.False(View(new(320, 180, 2240, 1260), Main).CoversMonitor); Assert.False(View(Main, Main, minimized: true).CoversMonitor); Assert.False(View(new(-8, -8, 2568, 1448), Main, framed: true).CoversMonitor); // maximized, with a hidden taskbar
    }

    [Fact]
    public void The_overlay_follows_the_window_of_cs2()
    {
        var o = new OverlayGuide(); o.Look(null, false, (150, 100)); Assert.False(o.Shown);
        o.Look(View(Main, Main), false, (150, 100)); Assert.True(o.Shown && o.Raise); Assert.Equal((32, 648), o.At); o.Look(View(Main, Main), false, (150, 100)); Assert.False(o.Raise); // nothing has changed
        o.Look(View(Second, Second), false, (150, 100)); Assert.True(o.Raise); Assert.Equal((2584, 286), o.At);
        o.Look(View(Second, Second, above: true), false, (150, 100)); Assert.True(o.Raise); // CS2 has put itself over the overlay
        o.Look(View(Second, Second, front: false), false, (150, 100)); Assert.False(o.Shown || o.Raise); // another program is in front
        o.Look(View(Second, Second), false, (150, 100)); Assert.True(o.Shown && o.Raise); o.Look(View(Second, Second, front: false), true, (150, 100)); Assert.True(o.Shown); // the window beside the game, or the overlay itself
        o.Look(View(new(-32000, -32000, -31840, -31972), Second, minimized: true, front: false), true, (150, 100)); Assert.False(o.Shown); o.Look(null, true, (150, 100)); Assert.False(o.Shown);
        o.Look(View(new(100, 100, 400, 300), Main), false, (150, 180)); Assert.Equal((103, 120), o.At); // it stays inside of a small window
    }

    [Fact]
    public void It_says_what_to_choose_when_cs2_does_not_cover_its_monitor()
    {
        var o = new OverlayGuide(); GameView small = View(new(320, 180, 2240, 1260), Main, true); for (int i = 1; i < OverlayGuide.Patience; i++) o.Look(small, false, (150, 100)); Assert.Equal("", o.Note); // it can still be on its way
        o.Look(small, false, (150, 100)); Assert.Equal("CS2 does not fill the screen. Choose Fullscreen Windowed in its video settings.", o.Note); o.Look(View(Main, Main), false, (150, 100)); Assert.Equal("", o.Note);
        for (int i = 0; i < 20; i++) o.Look(View(Main, Main, minimized: true, front: false), false, (150, 100)); Assert.Equal("", o.Note);
        o.Look(View(Main, Main), false, (150, 100), DisplayKind.Fullscreen); Assert.Equal("CS2 is in Fullscreen, which can hide the overlay. Choose Fullscreen Windowed in its video settings.", o.Note); o.Look(View(Main, Main), false, (150, 100), DisplayKind.FullscreenWindowed); Assert.Equal("", o.Note);
    }

    [Fact]
    public void Marked_parts_are_kept_for_each_demo_until_their_video_is_made()
    {
        var s = new AppSettings(); DemoClip a = new(100, 900, "Round 1, 0:05"), b = new(2000, 4000, "Round 2, all of it"); s.Marked.Set(@"C:\Demos\one.dem", new[] { a, b }); s.Marked.Set(@"C:\Demos\two.dem", new[] { b });
        AppSettings again = AppSettings.Parse(s.ToText()); Assert.Equal(new[] { a, b }, again.Marked.Of(@"c:\demos\ONE.dem")); Assert.Equal(new[] { b }, again.Marked.Of(@"C:\Demos\two.dem")); Assert.Empty(again.Marked.Of("other")); Assert.Empty(new AppSettings().Marked.Of(""));
        again.Marked.Moved(@"C:\Demos\two.dem", @"C:\Demos\new.dem"); Assert.Equal(new[] { b }, again.Marked.Of(@"C:\Demos\new.dem")); Assert.Empty(again.Marked.Of(@"C:\Demos\two.dem")); again.Marked.Set(@"C:\Demos\one.dem", Array.Empty<DemoClip>()); Assert.Empty(AppSettings.Parse(again.ToText()).Marked.Of(@"C:\Demos\one.dem"));
        for (int i = 0; i < 40; i++) again.Marked.Set($"{i}.dem", new[] { a }); Assert.Empty(AppSettings.Parse(again.ToText()).Marked.Of("0.dem")); Assert.Single(AppSettings.Parse(again.ToText()).Marked.Of("39.dem")); // the settings do not grow for ever
        Assert.Empty(AppSettings.Parse("{\"Marked\":[{\"File\":\"x\",\"Parts\":[{\"From\":5,\"To\":5,\"Name\":\"n\"},{\"From\":\"a\"},3]},{}]}").Marked.Of("x"));
    }

    [Fact]
    public void Parts_of_an_earlier_time_are_there_again()
    {
        DemoMatch m = new() { TickRate = 64, LastTick = 90000, Rounds = new[] { new MatchRound { Number = 1, From = 1000, To = 5000 } } }; var c = new DemoClips(m, new[] { new DemoClip(3000, 4000, "b"), new DemoClip(1000, 2000, "a") }); Assert.Equal(new[] { "a", "b" }, c.All.Select(x => x.Name));
        c.Mark(6000); c.End(6032); Assert.Null(c.Open); Assert.Equal(2, c.All.Count); c.Mark(6000); c.End(7000); Assert.Equal(7000, c.All[2].To); c.End(8000); Assert.Equal(3, c.All.Count); // CS2 was closed between "Start here" and "End here"
    }
}
