using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>A demo is watched in CS2: the mode of its window, the overlay above it, and what happens to the marked parts. The stand-in CS2 opens as its settings say.</summary>
[Collection("Windows")]
public sealed class WatchPageTests : IDisposable
{
    readonly StandIns pc = new(); readonly string root, demo;

    public WatchPageTests()
    {
        root = pc.Folder["samples"]; Directory.CreateDirectory(root); demo = pc.Folder.Write(@"matches\mirage.dem", "mirage"); var m = (Json.Map)Json.Parse(File.ReadAllText(DemoTests.RealMatch))!; m["rounds"] = new Json.List(m.Items("rounds").Maps.Where(r => r.Number("number") <= 9)); File.WriteAllText(Path.ChangeExtension(demo, ".json"), m.ToText());
        Directory.CreateDirectory(pc.Folder["config"]); File.WriteAllText(pc.Folder[@"config\loginusers.vdf"], "\"users\" { \"76561190000000001\" { \"AccountName\" \"a\" \"MostRecent\" \"1\" \"Timestamp\" \"5\" } }"); // Player 1
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); Installation.InTests = pc.At;
    }

    public void Dispose() { Installation.InTests = null; pc.Dispose(); }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out ScreenArea area);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
    static async Task Until(Func<bool> done, string what) { for (int i = 0; i < 300; i++) { if (done()) return; await Task.Delay(50); } Assert.Fail($"Waited too long: {what}"); }
    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static RecordPage Page(MainWindow w) => (RecordPage)((System.Windows.Documents.AdornerDecorator)w.PageHost.Child).Child;
    static string Mode(int fullscreen, int coop, int border) => $"\"video.cfg\"\r\n{{\r\n\t\"Version\"\t\t\"13\"\r\n\t\"setting.defaultres\"\t\t\"1280\"\r\n\t\"setting.defaultresheight\"\t\t\"960\"\r\n\t\"setting.fullscreen\"\t\t\"{fullscreen}\"\r\n\t\"setting.coop_fullscreen\"\t\t\"{coop}\"\r\n\t\"setting.nowindowborder\"\t\t\"{border}\"\r\n\t\"setting.name\"\t\t\"\u00e9\"\r\n}}\r\n";
    static readonly ScreenArea Main = GameWindow.Monitors()[0].Whole; string Display => pc.Folder["display.txt"];

    /// <summary>Watches until CS2 is closed, on a thread of its own as in the app.</summary>
    Task<Exception?> Watched(DemoWatch game) => Task.Factory.StartNew(() => { try { game.Run(m => { lock (pc.Said) pc.Said.Add(m); }); return null; } catch (Exception e) { return e; } }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    async Task<Task<Exception?>> Playing(DemoWatch game, Func<bool> there)
    {
        Task<Exception?> run = Watched(game); await Until(() => run.IsCompleted || there() && File.Exists(Display), "the demo"); Assert.True(!run.IsCompleted, $"{(run.IsCompleted ? await run : null)} {pc.Log}"); return run;
    }

    void AssertPutBack(string video) { Assert.Equal(video, File.ReadAllText(pc.VideoFile)); Assert.False(Directory.Exists(pc.At.VideoBackup)); Assert.False(Directory.Exists(pc.At.OwnBackup)); Assert.False(Directory.Exists(pc.At.DemoSettings)); Assert.False(Programs.IsRunning("cs2")); Assert.DoesNotContain(pc.Said, m => m.Kind == MessageKind.Problem); }

    /// <summary>The whole way with the real cs2-demo: the app, its copy of the settings, the start of the game, and the window that comes out of it.</summary>
    [Theory]
    [InlineData(0, 0, 0, "quit")]
    [InlineData(1, 0, 0, "quit")]
    [InlineData(1, 0, 0, "crash")]
    [InlineData(0, 1, 1, "player ends")]
    public async Task CS2_opens_in_fullscreen_windowed_whatever_the_user_has_and_nothing_of_it_stays(int fullscreen, int coop, int border, string end)
    {
        string real = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "own", "cs2-demo.exe"); if (!File.Exists(real)) return; // it was not built here. The job "Window and graphs" has it
        Directory.CreateDirectory(pc.Folder["own"]); File.Copy(real, pc.Folder[@"own\cs2-demo.exe"]); string video = Mode(fullscreen, coop, border); File.WriteAllText(pc.VideoFile, video); File.SetAttributes(pc.VideoFile, FileAttributes.ReadOnly); // some keep it like this, so that CS2 changes nothing
        var game = new DemoWatch(pc.At, demo, "76561190000000001", 5000, 90000); Assert.Empty(game.Problems()); int at = 0; game.Arrived += t => at = t; Task<Exception?> run = await Playing(game, () => at > 0);
        Assert.Equal(5000, at); Assert.Matches($@"^Fullscreen Windowed {Main.Width}x{Main.Height} -insecure -novid -vconport$", File.ReadAllText(Display)); GameWindow w = GameWindow.Find()!; Assert.True(w.CoversMonitor, $"{w.Bounds} on {w.Monitor}"); Assert.False(w.Framed); Assert.Equal(DisplayKind.FullscreenWindowed, game.Saved); Assert.Contains("playdemo \"" + demo + "\" start=101 end=90000\ndemo_gototick 5000\n", File.ReadAllText(pc.Folder["console.txt"]));
        Assert.True(Directory.Exists(pc.At.VideoBackup)); Assert.Equal(video, File.ReadAllText(pc.VideoFile)); game.GoTo(300); await Until(() => at == 300, "the way back"); // the part before the start can still be reached
        if (end == "quit") game.Quit(); else Programs.KillAll(end == "crash" ? "cs2" : "cs2-demo"); if (end == "player ends") { await Task.Delay(300); Programs.KillAll("cs2"); } Exception? why = await run; if (end == "player ends") Assert.IsType<InvalidOperationException>(why); else Assert.Null(why); AssertPutBack(video); Assert.True(File.GetAttributes(pc.VideoFile).HasFlag(FileAttributes.ReadOnly)); File.SetAttributes(pc.VideoFile, FileAttributes.Normal);
    }

    /// <summary>The PC goes off while the demo plays, and CS2 has written into the files of the user meanwhile.</summary>
    [Fact]
    public async Task After_a_power_cut_while_watching_the_own_settings_come_back()
    {
        string video = Mode(1, 0, 0), saved = pc.Folder["saved"]; File.WriteAllText(pc.VideoFile, video); var game = new DemoWatch(pc.At, demo, "", 1, 90000); int at = 0; game.Arrived += t => at = t; Task<Exception?> run = await Playing(game, () => at > 0); await Until(() => Directory.Exists(pc.At.OwnBackup), "the copy");
        void Copy(string from, string to) { foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) { string n = to + f.Substring(from.Length); Directory.CreateDirectory(Path.GetDirectoryName(n)!); File.Copy(f, n, true); } } Copy(pc.At.StateFolder, saved); game.Quit(); Assert.Null(await run); AssertPutBack(video);
        Copy(saved, pc.At.StateFolder); File.WriteAllText(pc.VideoFile, DisplayMode.FullscreenWindowed(video, 800, 600)); File.WriteAllText(pc.LimitFile, "changed"); List<string> said = EngineChecks.Repair(pc.At, 1); Assert.Contains(said, s => s.Contains("Your CS2 video settings from before it were put back")); Assert.Equal(video, File.ReadAllText(pc.VideoFile)); Assert.Contains("400", File.ReadAllText(pc.LimitFile)); Assert.False(Directory.Exists(pc.At.DemoSettings));
    }

    [Fact]
    public async Task The_window_of_the_game_is_seen_from_outside()
    {
        Assert.Null(GameWindow.Find()); using Process p = StandIns.Start(pc.At.Game, "demo 60", pc.Folder.Path); await Until(() => GameWindow.Find() != null, "the game"); GameWindow w = GameWindow.Find()!; w.BringToFront(); await Until(() => w.InFront == true, "the front");
        Assert.True(w.Exists && w.Framed); Assert.Equal((640, 400), (w.Bounds.Width, w.Bounds.Height)); Assert.Equal(Main, w.Monitor); Assert.False(w.CoversMonitor || w.Minimized);
        WindowTools.Minimize(w.Handle); await Until(() => w.Minimized, "the small window"); Assert.False(w.Look(IntPtr.Zero).CoversMonitor); w.BringToFront(); await Until(() => !w.Minimized && w.InFront == true, "the window again");
        Assert.True(await Task.Run(new DemoWatch(pc.At, demo, "", 1, 90000).CloseGame)); await Until(() => !w.Exists, "its end"); Assert.Null(GameWindow.Find());
        pc.Folder.Write("behavior.txt", "stays open"); using Process q = StandIns.Start(pc.At.Game, "demo 60", pc.Folder.Path); await Until(() => GameWindow.Find() != null, "the game that does not close"); Assert.False(await Task.Run(new DemoWatch(pc.At, demo, "", 1, 90000).CloseGame)); Assert.False(q.HasExited); // it is not ended by force
    }

    async Task<RecordPage> Open(MainWindow w, Action? before = null)
    {
        w.NavRecord.IsChecked = true; await Task.Delay(300); RecordPage r = Page(w); r.Warned = _ => throw new InvalidOperationException("It was turned off"); w.Model.Settings.Watching = new() { Warn = false }; before?.Invoke(); r.Picker.File = demo; try { await Until(() => r.Picker.Match != null, "the demo to be read"); } catch (Xunit.Sdk.XunitException) { Assert.Fail($"{r.Picker.State}: {r.Picker.Problem}"); } r.Folder.Text = pc.Folder["videos"]; Assert.True(r.Watch.IsEnabled, $"{r.Picker.Owner.Why} {r.Picker.Player} {r.Estimate.Text} {r.Problem.Text}"); return r;
    }

    [Fact]
    public void The_overlay_follows_the_game_without_cs_demo_manager()
    {
        pc.WithoutManager(); WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); RecordPage r = await Open(w, () => w.Model.Use(new OwnTools { Demos = true })); r.Wide.Text = ""; Assert.True(r.Watch.IsEnabled); /* the size of a video has nothing to do with it */ r.Rounds.SelectedIndex = 4; int fifth = (int)r.Picker.Match!.Rounds[4].From; Click(r.Watch);
            await Until(() => r.Beside?.Mark.IsEnabled == true || r.Problem.Text.Length > 0, "the demo"); Assert.Equal("", r.Problem.Text); Assert.Contains($"--from 1 --start {fifth} ", File.ReadAllText(pc.Folder["watched.txt"])); Assert.StartsWith($"Round {r.Picker.Match.Rounds[4].Number}, ", r.Beside!.Place.Text); GameWindow g = GameWindow.Find()!; Assert.True(g.CoversMonitor); g.BringToFront(); // Windows does not let every program do that itself while somebody works with another one
            await Until(() => r.Above?.IsVisible == true, "the overlay"); Overlay o = r.Above!; int style = GetWindowLong(o.Handle, -20); Assert.Equal(0x080000A8, style & 0x080000A8); // it takes no focus and no click, is no program of its own, and is on top
            Assert.Equal((Main.Left + Main.Width / 80, Main.Top + Main.Height * 45 / 100), (o.Bounds.Left, o.Bounds.Top)); Assert.False(g.IsAbove(o.Handle)); Assert.True(g.InFront); Assert.Equal("", o.Note.Text);
            // CS2 changes its mode: another place and size, and on top of everything
            SetWindowPos(g.Handle, (IntPtr)(-1), 200, 100, 800, 600, 0x10); await Until(() => o.Bounds.Left == 210 && o.Bounds.Top == 370 && !g.IsAbove(o.Handle), "the overlay in the small window"); await Until(() => !g.IsAbove(new System.Windows.Interop.WindowInteropHelper(r.Beside).Handle), "the window beside the game above it"); await Until(() => o.Note.Text.StartsWith("CS2 does not fill the screen.") && r.Beside.Wrong.IsVisible, "the note");
            SetWindowPos(g.Handle, (IntPtr)(-1), Main.Left, Main.Top, Main.Width, Main.Height, 0x10); await Until(() => o.Note.Text == "" && !o.Note.IsVisible && o.Bounds.Left == Main.Left + Main.Width / 80, "the overlay in the large window");
            WindowTools.Minimize(g.Handle); await Until(() => !o.IsVisible, "no overlay without the game"); g.BringToFront(); await Until(() => o.IsVisible && !g.IsAbove(o.Handle), "the overlay again");
            File.Copy(StandIns.Program, pc.Folder["someapp.exe"]); using (Process other = StandIns.Start(pc.Folder["someapp.exe"], "", pc.Folder.Path)) { await Until(() => WindowTools.MainWindow(other.Id) != IntPtr.Zero, "another program"); WindowTools.BringToFront(WindowTools.MainWindow(other.Id)); await Until(() => !o.IsVisible, "no overlay above another program"); other.Kill(); } g.BringToFront(); await Until(() => o.IsVisible, "the overlay above the game");
            r.Beside.Activate(); await Task.Delay(700); Assert.True(o.IsVisible); /* the window beside it belongs to the game */ r.Beside.Close(); await r.Recording; Assert.Null(r.Above); Assert.Equal("", r.Problem.Text); w.Close();
        });
        Assert.Equal(StandIns.Video, File.ReadAllText(pc.VideoFile));
    }

    /// <summary>For a PC with two monitors: CS2 opens on the one in its settings, in the size of that one, and the window beside it is on the other.</summary>
    [Fact]
    public void With_two_monitors_everything_is_where_cs2_is()
    {
        IReadOnlyList<ScreenInfo> all = GameWindow.Monitors(); if (all.Count < 2) return; ScreenArea second = all[1].Whole; File.WriteAllText(pc.VideoFile, Mode(1, 0, 0).Replace("\t\"setting.name\"", "\t\"setting.monitor_index\"\t\t\"1\"\r\n\t\"setting.name\""));
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); RecordPage r = await Open(w); Click(r.Watch); await Until(() => r.Above != null, "the demo"); GameWindow g = GameWindow.Find()!; g.BringToFront(); await Until(() => r.Above!.IsVisible, "the overlay"); Assert.Equal((second, true), (g.Monitor, g.CoversMonitor)); Assert.StartsWith($"Fullscreen Windowed {second.Width}x{second.Height}", File.ReadAllText(Display)); bool In(IntPtr window, ScreenArea of) { GetWindowRect(window, out ScreenArea b); return of.Contains(b); } IntPtr beside = new System.Windows.Interop.WindowInteropHelper(r.Beside!).Handle;
            await Until(() => In(r.Above!.Handle, second), "the overlay on the second monitor"); Assert.True(In(beside, Main)); SetWindowPos(g.Handle, IntPtr.Zero, Main.Left, Main.Top, Main.Width, Main.Height, 0x10); await Until(() => In(r.Above!.Handle, Main), "the overlay on the main monitor"); r.Beside!.Close(); await r.Recording; w.Close();
        });
    }

    [Fact]
    public void Marked_parts_survive_every_end()
    {
        IReadOnlyList<DemoClip> Saved() => AppSettings.Load(root, out _).Marked.Of(demo);
        WindowHost.Run(async () =>
        {
            async Task<WatchWindow> Watch(RecordPage r) { Click(r.Watch); await Until(() => r.Beside?.Mark.IsEnabled == true || r.Problem.Text.Length > 0, "the demo"); Assert.Equal("", r.Problem.Text); return r.Beside!; }
            MainWindow w = WindowHost.Open(root); RecordPage r = await Open(w); Assert.False(r.Marked.IsVisible); WatchWindow b = await Watch(r); Click(b.Whole); Assert.Single(Saved()); Click(b.Mark); await Task.Delay(1300);
            Programs.KillAll("cs2"); await r.Recording; Assert.Equal(2, Saved().Count); /* the one without an end too */ Assert.Equal((true, "Record the 2 marked parts"), (r.Marked.IsVisible, r.Marked.Content)); Assert.StartsWith("What you marked is kept.", r.Hint.Text);
            // the main window is closed while the demo plays
            b = await Watch(r); Assert.Equal(2, b.Clips.All.Count); Click(b.Forward); await Until(() => b.Mark.IsEnabled, "15 seconds later"); Click(b.Mark); await Task.Delay(1300); Click(b.Mark); int marked = b.Clips.All.Count; Assert.Equal(3, marked); await WindowHost.Shut(w); Assert.False(Programs.IsRunning("cs2")); Assert.Equal(marked, Saved().Count);
            // the video fails, and the other recorder gets the same parts
            w = WindowHost.Open(root); r = await Open(w); Assert.True(r.Marked.IsVisible); b = await Watch(r); pc.Folder.Write("behavior.txt", "no film"); Click(b.Make); await r.Recording; Assert.Equal("The video could not be made", r.Status.Text); Assert.True(r.Retry.IsVisible); string first = Parts(); Assert.Equal(marked, Saved().Count);
            pc.Folder.Write("behavior.txt", ""); Click(r.Retry); await r.Recording; Assert.True(r.Status.Text == "Your video is ready", r.Log.Text + r.Problem.Text); Assert.Equal(first, Parts()); Assert.Contains("clips", Path.GetFileName((string)r.Hint.ToolTip)); Assert.Empty(Saved()); Assert.False(r.Marked.IsVisible); /* they have their video */ w.Close();
        });
        string Parts() => string.Join(" ", ((Json.Map)Json.Parse(File.ReadAllText(pc.Folder["video.json"]))!).Items("sequences").Maps.Select(s => $"{s.Number("startTick")}-{s.Number("endTick")}"));
    }

    [Fact]
    public void An_open_cs2_is_only_closed_after_a_yes()
    {
        WindowHost.Run(async () =>
        {
            MainWindow w = WindowHost.Open(root); RecordPage r = await Open(w); using Process own = StandIns.Start(pc.At.Game, "demo 60", pc.Folder.Path); await Until(() => GameWindow.Find() != null, "the game of the user"); int asked = 0;
            r.CloseAgreed = () => { asked++; return false; }; Click(r.Watch); await r.Recording; Assert.Equal((1, false, ""), (asked, own.HasExited, r.Problem.Text)); Assert.Null(r.Beside);
            r.CloseAgreed = () => { asked++; return true; }; pc.Folder.Write("behavior.txt", "stays open"); Click(r.Watch); await r.Recording; Assert.StartsWith("CS2 did not close.", r.Problem.Text); Assert.False(own.HasExited); Assert.True(r.Watch.IsEnabled);
            pc.Folder.Write("behavior.txt", ""); Click(r.Watch); await Until(() => asked == 3 && (r.Beside?.Mark.IsEnabled == true || r.Problem.Text.Length > 0), "the demo"); Assert.Equal((3, true, ""), (asked, own.HasExited, r.Problem.Text)); r.Beside!.Close(); await r.Recording; w.Close();
        });
    }
}
