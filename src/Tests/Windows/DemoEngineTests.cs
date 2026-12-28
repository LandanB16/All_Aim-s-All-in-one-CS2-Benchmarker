using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Xunit;

namespace Cs2Benchmark.Tests.Windows;

[Collection("Windows")]
public sealed class DemoEngineTests : IDisposable
{
    readonly TempFolder tmp = new(); public void Dispose() => tmp.Dispose();

    // ---------- library ----------

    [Fact]
    public void Demos_are_found_read_once_and_remembered()
    {
        using var pc = new StandIns(); string folder = pc.Folder["matches"], demo = Path.Combine(folder, "below", "one.dem"); Directory.CreateDirectory(Path.GetDirectoryName(demo)!); File.WriteAllText(demo, "demo");
        File.WriteAllText(pc.At.DemoManagerSettings, new Json.Map { ["folders"] = new Json.List { new Json.Map { ["path"] = folder, ["includeSubFolders"] = true } } }.ToText());
        var library = new DemoLibrary(pc.At); Assert.Contains(library.Files(), f => f.FullName == demo); Assert.Null(library.Known(demo));
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); DemoMatch match = library.Read(demo, new(), CancellationToken.None); Assert.NotEmpty(match.Rounds); Assert.Same(match, library.Known(demo));
        var again = new DemoLibrary(pc.At); Assert.Equal(match.Rounds.Count, again.Known(demo)!.Rounds.Count); File.AppendAllText(demo, "changed"); Assert.Null(again.Known(demo));
        File.WriteAllText(Path.Combine(pc.At.StateFolder, "demos.json"), "{ damaged"); Assert.Null(new DemoLibrary(pc.At).Known(demo));
        using var stop = new CancellationTokenSource(); stop.Cancel(); Assert.ThrowsAny<OperationCanceledException>(() => new DemoLibrary(pc.At).Read(demo, new(), stop.Token));
    }

    /// <summary>CS Demo Manager is not installed here. What one of the two has read is known for the other one too.</summary>
    [Fact]
    public void Our_own_program_reads_demos_without_CS_Demo_Manager()
    {
        using StandIns pc = new StandIns().WithoutManager(); var own = new OwnTools { Demos = true }; string demo = pc.Folder["one.dem"], broken = pc.Folder["broken.dem"]; File.WriteAllText(demo, "demo"); File.WriteAllText(broken, "demo"); File.WriteAllText(pc.Folder["broken.json"], "{ no"); File.Copy(Path.Combine(AppContext.BaseDirectory, "Data", "own-demo.json"), pc.Folder["one.json"]);
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); var library = new DemoLibrary(pc.At); Assert.Equal((true, false), (library.CanRead(own), library.CanRead(new()))); string Fails(string file, OwnTools tools) => Assert.ThrowsAny<Exception>(() => library.Read(file, tools, CancellationToken.None)).Message;
        Assert.Equal($"Not found: {pc.At.DemoAnalyzer}. Update CS Demo Manager", Fails(demo, new())); Assert.Equal("The demo could not be analyzed: the demo is damaged", Fails(broken, own)); DemoMatch match = library.Read(demo, own, CancellationToken.None); Assert.Equal(("de_test", 2), (match.Map, match.Rounds.Count)); Assert.Same(match, library.Read(demo, new(), CancellationToken.None)); Assert.Equal(2, new DemoLibrary(pc.At).Read(demo, new(), CancellationToken.None).Rounds.Count);
        pc.Folder.Write("behavior.txt", "slow reading"); string other = pc.Folder["two.dem"]; File.WriteAllText(other, "demo"); using var stop = new CancellationTokenSource(200); Assert.ThrowsAny<OperationCanceledException>(() => library.Read(other, own, stop.Token)); Assert.False(Programs.IsRunning("cs2-demo"));
        File.Delete(pc.At.OwnDemo); Assert.False(library.CanRead(own)); Assert.Equal($"Not found: {pc.At.OwnDemo}. Update CS2 Benchmark, which brings cs2-demo", Fails(other, own));
    }

    [Fact]
    public void The_map_is_in_the_head_of_a_demo()
    {
        // how it is in a real demo: the field number, the length, the name, and right after it the number of the next field
        File.WriteAllBytes(tmp["a.dem"], Encoding.ASCII.GetBytes("PBDEMS2\0\x0f\0\0\0\x20\0\0\0\"\rSourceTV Demo*\tde_mirage2!/opt/srcds/cs2/csgo_v2000228/csgo8")); Assert.Equal("de_mirage", DemoLibrary.MapOf(tmp["a.dem"]));
        File.WriteAllText(tmp["old.dem"], "HL2DEMO\0 and so on"); Assert.Contains("CS:GO", Assert.Throws<NotSupportedException>(() => new DemoLibrary(new Installation { StateFolder = tmp["state"], DemoAnalyzer = tmp["none.exe"] }).Read(tmp["old.dem"], new(), CancellationToken.None)).Message);
        File.WriteAllText(tmp["b.dem"], "nothing"); Assert.Equal("", DemoLibrary.MapOf(tmp["b.dem"])); Assert.Equal("", DemoLibrary.MapOf(tmp["missing.dem"]));
    }

    [Fact]
    public void Accounts_are_sorted_by_their_last_use()
    {
        static string User(string end, int time) => $"\"765611900000000{end}\"\n{{\n\"AccountName\" \"x\"\n\"Timestamp\"\t\t\"{time}\"\n}}\n";
        Assert.Equal(new[] { "76561190000000012", "76561190000000013", "76561190000000011" }, DemoManager.UsersByTime(User("11", 5) + User("12", 900) + User("13", 70)));
    }

    // ---------- videos ----------

    static VideoRequest Video(StandIns pc) => new() { Root = pc.Folder["results"], DemoFile = pc.Folder["my demo.dem"], Folder = pc.Folder["videos"], Name = "clip", Player = "1", PlayerName = "me", Parts = new[] { (100, 200) }, ConfigFile = "autoexec.cfg" };
    static StandIns WithConfig() { var pc = new StandIns(); string cfg = Path.Combine(pc.At.Csgo, "cfg"); Directory.CreateDirectory(cfg); foreach (string n in new[] { "zoom.cfg", "autoexec.cfg", "a b.cfg" }) File.WriteAllText(Path.Combine(cfg, n), ""); return pc; }

    static T Alone<T>(Func<T> work) // the mark of a test belongs to the thread that took it
    {
        T? result = default; Exception? error = null; var t = new Thread(() => { try { result = work(); } catch (Exception e) { error = e; } }); t.Start(); t.Join(); return error == null ? result! : throw new AggregateException(error);
    }

    static string Record(StandIns pc, VideoRequest r, StopSignal? signal = null)
    {
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); using StopSignal? own = signal == null ? new StopSignal("video" + Guid.NewGuid().ToString("N")) : null;
        return Alone(() => DemoVideo.Record(pc.At, r, signal ?? own!, new Reporter(m => { lock (pc.Said) pc.Said.Add(m); })));
    }
    static string Fails(StandIns pc, VideoRequest r) => Assert.Throws<AggregateException>(() => Record(pc, r)).InnerException!.Message;

    [Fact]
    public void A_video_is_recorded_with_the_own_settings()
    {
        using StandIns pc = WithConfig(); Assert.Equal(@"below\a.cfg", DemoVideo.ConfigName(pc.At, Path.Combine(pc.At.Csgo, @"cfg\below\a.cfg"))); Assert.Equal(@"C:\a.cfg", DemoVideo.ConfigName(pc.At, @"C:\a.cfg")); string cfg = Path.GetDirectoryName(pc.VideoFile)!; Assert.Contains("HUD were not found", DemoVideo.OwnSettingsNote(pc.At));
        File.WriteAllText(Path.Combine(cfg, "cs2_user_convars_0_slot0.vcfg"), "\"cl_crosshairsize$0\"\t\"1.5\"\n\"sensitivity$0\"\t\"9\"\n"); File.WriteAllText(Path.Combine(cfg, "cs2_machine_convars.vcfg"), "\"hud_scaling$1\"\t\"0.9\"\n"); Assert.StartsWith("Your graphics, crosshair, viewmodel and HUD are always used.", DemoVideo.OwnSettingsNote(pc.At));
        Assert.Equal(pc.Folder[@"videos\clip.mp4"], Record(pc, Video(pc))); Assert.Equal("film", File.ReadAllText(pc.Folder[@"videos\clip.mp4"])); Assert.Single(Directory.GetFileSystemEntries(pc.Folder["videos"])); // nothing else is left there
        string config = File.ReadAllText(pc.Folder["video.json"]); Assert.Contains("cl_crosshairsize 1.5\\nhud_scaling 0.9\\nexec autoexec\\nvolume 1", config); Assert.DoesNotContain("sensitivity", config); Assert.Contains("\"recordingSystem\":\"HLAE\"", config.Replace(" ", ""));
        Assert.Contains("\"setting.defaultres\" \"1920\"", File.ReadAllText(pc.Folder["graphics-in-use.txt"])); Assert.Contains("Using your graphics settings and 2 of your settings", pc.Log); Assert.Contains("Recording 1 sequence", pc.Log); Assert.Contains("Converting", pc.Log); Assert.Contains("Text: Saved as " + pc.Folder[@"videos\clip.mp4"], pc.Log); Assert.DoesNotContain("Video generated", pc.Log); pc.AssertCleanedUp();
        Assert.Equal(pc.Folder[@"videos\clip (2).mp4"], Record(pc, Video(pc) with { Parts = new[] { (100, 200), (300, 400) }, Recorder = VideoRecorder.Game })); Assert.Equal("joined film", File.ReadAllText(pc.Folder[@"videos\clip (2).mp4"])); Assert.Contains("\"recordingSystem\":\"CS\"", File.ReadAllText(pc.Folder["video.json"]).Replace(" ", "")); pc.AssertCleanedUp();
    }

    /// <summary>The tools have trouble with some signs, so they only see the plain name. An existing video is never replaced.</summary>
    [Fact]
    public void A_video_gets_the_name_that_the_user_wants()
    {
        using StandIns pc = WithConfig(); const string wanted = "J\u00fcrgen's 100% Mirage"; VideoRequest r = Video(pc) with { Called = wanted }; Directory.CreateDirectory(pc.Folder["videos"]); File.WriteAllText(pc.Folder[$@"videos\{wanted}.mp4"], "mine");
        Assert.Equal(pc.Folder[$@"videos\{wanted} (2).mp4"], Record(pc, r)); Assert.Equal(("mine", "film"), (File.ReadAllText(pc.Folder[$@"videos\{wanted}.mp4"]), File.ReadAllText(pc.Folder[$@"videos\{wanted} (2).mp4"]))); string told = File.ReadAllText(pc.Folder["video.json"]); Assert.Contains("\"clip\"", told); Assert.DoesNotContain("100%", told); pc.AssertCleanedUp();
        var o = new VideoOptions(); o.Set(VideoOptions.Join, "false"); string folder = Record(pc, r with { Options = o, Parts = new[] { (100, 200), (300, 400) } }); Assert.Equal(pc.Folder[$@"videos\{wanted}"], folder); Assert.Equal(2, Directory.GetFiles(folder).Length); pc.AssertCleanedUp();
        using (StandIns other = WithConfig()) { other.Folder.Write("behavior.txt", "second fails"); Assert.EndsWith($"What was finished before it is here: {other.Folder[$@"videos\{wanted} (not complete).mp4"]}", Fails(other, Long(other) with { Called = wanted })); other.AssertCleanedUp(); }
        // the PC was switched off: once before the video was at its place, and once right after that
        string work = pc.Folder[@"videos\clip (recording)"]; void Left(bool film) { if (film) SafeFile.WriteNew(Path.Combine(work, "result", "clip.mp4"), new byte[] { 1 }); else Directory.CreateDirectory(Path.Combine(work, "result")); SafeFile.WriteNew(pc.At.RecordingState, Encoding.UTF8.GetBytes(new Json.Map { ["Work"] = work, ["Folder"] = pc.Folder["videos"], ["Name"] = "clip", ["Called"] = wanted, ["Parts"] = 1, ["Pieces"] = 1, ["Done"] = true }.ToText())); }
        Left(true); Assert.Contains($"Its video is now here: {pc.Folder[$@"videos\{wanted} (3).mp4"]}", DemoVideo.Repair(pc.At)); Left(false); Assert.Contains($"Its video was already finished. It is in {pc.Folder["videos"]}", DemoVideo.Repair(pc.At)); Assert.False(Directory.Exists(work)); pc.AssertCleanedUp();
    }

    [Fact]
    public void A_video_that_failed_is_never_called_ready()
    {
        using StandIns pc = WithConfig(); pc.Folder.Write("behavior.txt", "no film"); string said = Fails(pc, Video(pc)); Assert.Contains("CS Demo Manager says: FFmpeg returned an error. After an update of CS2, HLAE often needs one too. CS Demo Manager updates it on the video page of a match. You can also try to record with CS2 itself", said); Assert.DoesNotContain("frame=", said);
        Assert.Empty(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp(); // half a film was there
        pc.Folder.Write("behavior.txt", "stuck"); Assert.Contains("Nothing happened for", Fails(pc, Video(pc) with { Name = "stuck" })); Assert.Empty(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp();
        pc.Folder.Write("behavior.txt", ""); VideoRequest ok = Video(pc);
        foreach ((VideoRequest r, string says) in new[] { (ok with { ConfigFile = "gone.cfg" }, "is not in the cfg folder"), (ok with { Folder = @"Q:\clips" }, @"Q:\ is not there. Choose another folder"), (ok with { Width = 1921 }, "even numbers"), (ok with { Width = 100 }, "at least 800 x 600"), (ok with { Parts = Array.Empty<(int, int)>() }, "nothing to record"), (ok with { DemoFile = pc.Folder["gone.dem"] }, "Not found"), (ok with { DemoFile = "C:\\d\u00e9mos\\a.dem" }, "plain Latin letters"), (ok with { Parts = new[] { (1, 64 * 3_000_000) }, Recorder = VideoRecorder.Game }, "Record with HLAE") }) Assert.Contains(says, Fails(pc, r));
    }

    static Json.Map Config(StandIns pc, int run) => (Json.Map)Json.Parse(File.ReadAllText(pc.Folder[$"video-{run}.json"]))!;
    /// <summary>Four rounds, and CS2 starts again after two.</summary>
    static VideoRequest Long(StandIns pc) { var o = new VideoOptions(); Assert.Null(o.Set(VideoOptions.RoundsPerPiece, "2")); return Video(pc) with { Recorder = VideoRecorder.Game, Options = o, Parts = new[] { (100, 4000) }, RoundStarts = new[] { 100, 1100, 2100, 3100 } }; }

    [Fact]
    public void A_long_recording_of_CS2_itself_is_made_in_pieces_and_joined()
    {
        using StandIns pc = WithConfig(); Assert.Equal(pc.Folder[@"videos\clip.mp4"], Record(pc, Long(pc))); Assert.Equal("film + film 2", File.ReadAllText(pc.Folder[@"videos\clip.mp4"])); Assert.Single(Directory.GetFileSystemEntries(pc.Folder["videos"]));
        (double?, double?)[] parts = new[] { 1, 2 }.Select(i => Config(pc, i).Items("sequences").Maps.Single()).Select(s => (s.Number("startTick"), s.Number("endTick"))).ToArray(); Assert.Equal(new (double?, double?)[] { (100, 2100), (2100, 4000) }, parts);
        Assert.Contains("Text: Piece 2 of 2", pc.Log); Assert.Equal(2, pc.Said.Count(m => m.Text.StartsWith("Recording ", StringComparison.Ordinal))); Assert.DoesNotContain(pc.Said, m => m.Kind == MessageKind.Problem); pc.AssertCleanedUp();
        // it cannot be joined, so the pieces are given as they are
        pc.Folder.Write("behavior.txt", "cannot join"); string folder = Record(pc, Long(pc) with { Name = "other" }); Assert.Equal(pc.Folder[@"videos\other"], folder); Assert.Equal(new[] { "other 01.mp4", "other 02.mp4" }, Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n)); Assert.Contains("Conversion failed!", pc.Log); pc.AssertCleanedUp(1);
    }

    [Fact]
    public void The_finished_pieces_survive_an_error()
    {
        using StandIns pc = WithConfig(); pc.Folder.Write("behavior.txt", "second fails"); string kept = pc.Folder[@"videos\clip (not complete).mp4"], said = Fails(pc, Long(pc)); Assert.EndsWith($"What was finished before it is here: {kept}", said); Assert.Equal("film", File.ReadAllText(kept)); Assert.Single(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp();
        // the PC was switched off
        string work = pc.Folder[@"videos\clip (recording)"]; SafeFile.WriteNew(Path.Combine(work, "result", "clip 01.mp4"), new byte[] { 1 }); SafeFile.WriteNew(Path.Combine(work, "piece 2", "x", "clip.mp4"), new byte[] { 2 });
        SafeFile.WriteNew(pc.At.RecordingState, Encoding.UTF8.GetBytes(new Json.Map { ["Work"] = work, ["Folder"] = pc.Folder["videos"], ["Name"] = "clip", ["Parts"] = 1, ["Pieces"] = 3 }.ToText())); string now = pc.Folder[@"videos\clip (not complete) (2).mp4"];
        Assert.Contains($"Its video is now here: {now}. Only its first rounds were recorded", DemoVideo.Repair(pc.At)); Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(now)); Assert.False(Directory.Exists(work)); pc.AssertCleanedUp();
    }

    [Fact]
    public void Single_parts_and_pictures_come_in_a_folder()
    {
        using StandIns pc = WithConfig(); var o = new VideoOptions(); o.Set(VideoOptions.Join, "false"); VideoRequest r = Video(pc) with { Options = o, Parts = new[] { (100, 200), (300, 400) } }; string folder = Record(pc, r);
        Assert.Equal(pc.Folder[@"videos\clip"], folder); Assert.Equal(new[] { "sequence-1-tick-100-to-200.mp4", "sequence-2-tick-300-to-400.mp4" }, Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n)); Assert.Empty(Directory.GetDirectories(folder)); pc.AssertCleanedUp();
        o = new VideoOptions(); o.Set(VideoOptions.Output, "images"); folder = Record(pc, r with { Options = o, Name = "pictures" }); Assert.Equal(new[] { "1-sequence", "2-sequence" }, Directory.GetDirectories(folder).Select(Path.GetFileName).OrderBy(n => n)); Assert.Empty(Directory.GetFiles(folder)); pc.AssertCleanedUp();
    }

    /// <summary>CS Demo Manager only takes these from its own settings, which are as before afterwards.</summary>
    [Fact]
    public void Another_HLAE_is_only_set_during_the_recording()
    {
        using StandIns pc = WithConfig(); string hlae = pc.Folder["HLAE.exe"]; var o = new VideoOptions(); o.Set(VideoOptions.HlaeFile, hlae); Assert.Null(o.Set(VideoOptions.Launch, "-high")); Assert.Contains("Own HLAE was not found", Fails(pc, Video(pc) with { Options = o })); File.WriteAllText(hlae, "x");
        string? during = null; Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); using var stop = new StopSignal("video" + Guid.NewGuid().ToString("N"));
        Alone(() => DemoVideo.Record(pc.At, Video(pc) with { Options = o }, stop, new Reporter(m => { if (m.Text.StartsWith("Recording ", StringComparison.Ordinal)) during = File.ReadAllText(pc.At.DemoManagerSettings); })));
        Assert.Equal("-high", ((Json.Map)Json.Parse(during!)!).Child("playback")!.Text("launchParameters")); Json.Map set = ((Json.Map)Json.Parse(during!)!).Child("video")!.Child("hlae")!; Assert.Equal((true, hlae), (set.Flag("customLocationEnabled"), set.Text("customExecutableLocation"))); pc.AssertCleanedUp();
    }

    /// <summary>CS2 can only run the files in its own folder.</summary>
    [Fact]
    public void A_cfg_file_from_anywhere_can_be_used()
    {
        using StandIns pc = WithConfig(); string mine = pc.Folder["my settings.cfg"]; File.WriteAllText(mine, "// for videos\r\ncl_drawhud 0 // no HUD\r\nbind \"k\" \"say http://a.b\"\r\n"); Record(pc, Video(pc) with { ConfigFile = mine });
        string cfg = Config(pc, 1).Items("sequences").Maps.Single().Text("cfg")!; Assert.Contains("cl_drawhud 0\nbind \"k\" \"say http://a.b\"\n", cfg); Assert.DoesNotContain("exec", cfg); Assert.Contains("The cfg file was not found", Fails(pc, Video(pc) with { ConfigFile = mine + "x" })); pc.AssertCleanedUp();
    }

    /// <summary>CS Demo Manager also calls a video done when CS2 was closed too early.</summary>
    [Fact]
    public void The_real_length_of_a_video_is_read()
    {
        byte[] Box(string name, params byte[][] inside) { byte[] all = inside.SelectMany(b => b).ToArray(); int n = all.Length + 8; return new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }.Concat(Encoding.ASCII.GetBytes(name)).Concat(all).ToArray(); }
        byte[] Number(long n, int bytes) => Enumerable.Range(0, bytes).Select(i => (byte)(n >> 8 * (bytes - 1 - i))).ToArray(); byte[] head = Box("ftyp", new byte[12]), pictures = Box("mdat", new byte[5000]);
        File.WriteAllBytes(tmp["a.mp4"], head.Concat(pictures).Concat(Box("moov", Box("free", new byte[3]), Box("mvhd", new byte[12], Number(1000, 4), Number(85_250, 4)))).ToArray()); Assert.Equal(85.25, FilmFile.Seconds(tmp["a.mp4"]));
        File.WriteAllBytes(tmp["b.mp4"], head.Concat(Box("moov", Box("mvhd", new byte[] { 1, 0, 0, 0 }, new byte[16], Number(90_000, 4), Number(90_000L * 7200, 8)))).Concat(pictures).ToArray()); Assert.Equal(7200, FilmFile.Seconds(tmp["b.mp4"]));
        File.WriteAllText(tmp["c.mp4"], "film"); File.WriteAllBytes(tmp["d.mp4"], head.Concat(new byte[] { 0, 0, 0, 0, 1 }).ToArray()); File.WriteAllBytes(tmp["e.mp4"], Box("moov", Box("mvhd", new byte[3]))); Assert.All(new[] { "c.mp4", "d.mp4", "e.mp4", "gone.mp4" }, f => Assert.Null(FilmFile.Seconds(tmp[f])));
    }

    [Fact]
    public void A_folder_with_unusual_signs_is_no_problem()
    {
        using StandIns pc = WithConfig(); string folder = pc.Folder["Jo\u00ebl's videos"]; Assert.Equal(Path.Combine(folder, "clip.mp4"), Record(pc, Video(pc) with { Folder = folder, Parts = new[] { (100, 200), (300, 400) } })); pc.AssertCleanedUp();
        string made = ((Json.Map)Json.Parse(File.ReadAllText(pc.Folder["video.json"]))!).Text("outputFolderPath")!; Assert.All(made, c => Assert.InRange(c, ' ', '~')); Assert.DoesNotContain("'", made); Assert.False(Directory.Exists(made));
    }

    [Fact]
    public void A_recording_that_is_stopped_leaves_nothing_behind()
    {
        using StandIns pc = WithConfig(); pc.Folder.Write("behavior.txt", "long video"); using var stop = new StopSignal("video" + Guid.NewGuid().ToString("N"));
        ThreadPool.QueueUserWorkItem(_ => { while (!Programs.IsRunning("cs2")) Thread.Sleep(50); Thread.Sleep(500); stop.Stop(false); });
        Assert.IsType<StoppedException>(Assert.Throws<AggregateException>(() => Record(pc, Video(pc), stop)).InnerException); Assert.Empty(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp();
    }

    /// <summary>The settings come back as soon as CS2 is closed, because then the PC can be used again. A stop only ends the work at the file.</summary>
    [Fact]
    public void A_recording_can_be_stopped_while_the_file_is_made()
    {
        using StandIns pc = WithConfig(); pc.Folder.Write("behavior.txt", "slow film"); using var stop = new StopSignal("video" + Guid.NewGuid().ToString("N")); string? during = null;
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path);
        Assert.IsType<StoppedException>(Assert.Throws<AggregateException>(() => Alone(() => DemoVideo.Record(pc.At, Video(pc) with { Recorder = VideoRecorder.Game }, stop, new Reporter(m => { lock (pc.Said) pc.Said.Add(m); if (m.Text.StartsWith("Converting", StringComparison.Ordinal)) { during = File.ReadAllText(pc.VideoFile); stop.Stop(false); } })))).InnerException);
        Assert.Equal(StandIns.Video, during); Assert.Empty(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp();
    }

    [Fact]
    public void What_CS2_saves_during_a_recording_is_put_back()
    {
        using StandIns pc = WithConfig(); string folder = pc.At.RecordingFolder, own = Path.Combine(folder, "cs2_user_keys_0_slot0.vcfg"), crosshair = Path.Combine(folder, "cs2_user_convars_0_slot0.vcfg"); Directory.CreateDirectory(folder); File.WriteAllText(own, "keys"); File.WriteAllText(crosshair, "mine");
        Record(pc, Video(pc)); Assert.Equal(new[] { crosshair, own }, Directory.GetFiles(folder).OrderBy(f => f, StringComparer.Ordinal)); Assert.Equal(("keys", "mine"), (File.ReadAllText(own), File.ReadAllText(crosshair)));

        // the settings of the user themselves, also the ones in the cloud of Steam. Nothing is deleted there
        string cloud = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(pc.VideoFile)!, @"..\..\remote\cs2_user_convars_0_slot0.vcfg")); SafeFile.WriteNew(cloud, Encoding.UTF8.GetBytes("volume 0.3")); Record(pc, Video(pc)); Assert.Equal("volume 0.3", File.ReadAllText(cloud)); Assert.Equal(StandIns.Video, File.ReadAllText(pc.VideoFile)); Assert.False(Directory.Exists(pc.At.OwnBackup));
        var mine = new RecordingSettings(pc.At, true); mine.Keep(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(cloud)!, ".."))); File.WriteAllText(cloud, "volume 1"); string later = Path.Combine(Path.GetDirectoryName(cloud)!, "later.txt"); File.WriteAllText(later, "new"); Assert.Contains("Your own CS2 settings from before it were put back", Alone(() => Assert.Single(EngineChecks.Repair(pc.At, 1)))); Assert.Equal(("volume 0.3", "new", false), (File.ReadAllText(cloud), File.ReadAllText(later), mine.IsPending)); File.Delete(later);

        // the user has played for days since then
        mine.Keep(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(cloud)!, ".."))); File.WriteAllText(cloud, "volume 0.7"); File.SetLastWriteTimeUtc(cloud, DateTime.UtcNow.AddDays(2)); string stays = Alone(() => Assert.Single(EngineChecks.Repair(pc.At, 1))); Assert.Contains("Your own CS2 settings were changed long after it, so they stay as they are", stays); Assert.Equal(("volume 0.7", false), (File.ReadAllText(cloud), mine.IsPending));
        Assert.Equal("volume 0.3", File.ReadAllText(Path.Combine(stays.Substring(stays.LastIndexOf(" are in ", StringComparison.Ordinal) + 8), "files", "remote", Path.GetFileName(cloud))));

        // the PC was switched off in the middle of a recording
        var kept = new RecordingSettings(pc.At); Assert.Null(kept.Repair()); kept.Keep(folder); File.WriteAllText(crosshair, "video"); File.Delete(own); SafeFile.WriteNew(Path.Combine(folder, "new.txt"), new byte[] { 1 });
        Assert.Contains("still have to be put back", Fails(pc, Video(pc))); Assert.Contains("from before it were put back. The ones they replaced are in", Alone(() => Assert.Single(EngineChecks.Repair(pc.At, 1))));
        Assert.Equal(new[] { crosshair, own }, Directory.GetFiles(folder).OrderBy(f => f, StringComparer.Ordinal)); Assert.Equal(("keys", "mine"), (File.ReadAllText(own), File.ReadAllText(crosshair))); Assert.False(kept.IsPending); Assert.Equal("video", File.ReadAllText(Path.Combine(Assert.Single(Directory.GetDirectories(pc.At.StateFolder, "recording-replaced-*")), Path.GetFileName(crosshair))));
        kept.Keep(folder); File.WriteAllText(Path.Combine(pc.At.RecordingBackup, "files", Path.GetFileName(own)), "half"); Assert.Contains("damaged", kept.Repair()); Assert.False(kept.IsPending); Assert.Equal("keys", File.ReadAllText(own));

        // the user has chosen another folder for HLAE in CS Demo Manager
        string other = pc.Folder["hlae cfg"]; File.WriteAllText(pc.Folder["settings.json"], new Json.Map { ["video"] = new Json.Map { ["hlae"] = new Json.Map { ["configFolderEnabled"] = true, ["configFolderPath"] = other } } }.ToText());
        pc.Folder.Write("behavior.txt", "other folder"); File.Delete(pc.Folder["graphics-in-use.txt"]); Record(pc, Video(pc)); Assert.Contains("\"1920\"", File.ReadAllText(pc.Folder["graphics-in-use.txt"])); Assert.Empty(Directory.GetFiles(Path.Combine(other, "cfg")));
    }

    /// <summary>CS Demo Manager deletes everything in these folders when CS2 itself records, also what somebody has recorded there before.</summary>
    [Fact]
    public void Own_recordings_in_the_folder_of_CS2_are_never_deleted()
    {
        using StandIns pc = WithConfig(); string mine = Path.Combine(pc.At.Csgo, "movie", "mine.wav"); SafeFile.WriteNew(mine, new byte[] { 1 }); Assert.Contains("CS Demo Manager deletes everything there", Fails(pc, Video(pc) with { Recorder = VideoRecorder.Game })); Assert.True(File.Exists(mine));
        // the folder of its plugin is deleted after every recording, so the other recorder does not help
        string picture = Path.Combine(pc.At.Csgo, "csdm", "movie", "mine.tga"); SafeFile.WriteNew(picture, new byte[] { 1 }); Directory.Delete(Path.GetDirectoryName(mine)!, true); string said = Fails(pc, Video(pc)); Assert.EndsWith("Move them to another place", said); Assert.True(File.Exists(picture));
    }

    [Fact]
    public void Only_a_failure_that_another_recorder_can_avoid_suggests_one()
    {
        using StandIns pc = WithConfig(); Exception Failure() => Assert.Throws<AggregateException>(() => Record(pc, Video(pc))).InnerException!;
        pc.Folder.Write("behavior.txt", "no steam"); Exception e = Failure(); Assert.IsType<InvalidOperationException>(e); Assert.EndsWith("make sure Steam is running and you are connected", e.Message);
        pc.Folder.Write("behavior.txt", "no film"); Assert.IsType<VideoFailedException>(Failure());
        pc.Folder.Write("behavior.txt", "closed by hand"); e = Failure(); Assert.IsType<VideoFailedException>(e); Assert.StartsWith("CS2 closed before everything was recorded. If you did not close it yourself", e.Message);
        pc.Folder.Write("behavior.txt", "full queue"); e = Failure(); Assert.IsType<InvalidOperationException>(e); Assert.Contains("2 other videos in its queue", e.Message); pc.AssertCleanedUp();
    }

    [Fact]
    public void A_playback_from_before_the_round_is_told_twice_whom_to_show()
    {
        var data = (Json.Map)Json.Parse("""{"players":{"7":{"name":"me","userId":4}}}""")!; var pick = new DemoRound { StartTick = 100, ViewTicks = new[] { 400, 500 }, Player = "7" };
        Assert.Equal("watch \"a.dem\" --tick 100 --exec \"900:quit\" --exec \"132:fps_max -1\" --exec \"228:fps_max -1\" --focus-player 7 --exec \"400:spec_mode 1\" --exec \"400:spec_player 5\" --exec \"500:spec_mode 1\" --exec \"500:spec_player 5\"", DemoTest.Arguments("a.dem", pick, data, 900)); Assert.EndsWith("--focus-player 7", DemoTest.Arguments("a.dem", pick with { ViewTicks = Array.Empty<int>() }, data, 900));
        Assert.EndsWith("--focus-player 7", DemoTest.Arguments("a.dem", pick, (Json.Map)Json.Parse("""{"players":{"7":{"name":"me"}}}""")!, 900)); // an older analyzer does not know the number
    }

    /// <summary>It gets the number of the player as it is in the demo, and 0 is one too.</summary>
    [Fact]
    public void Our_own_player_is_told_the_same()
    {
        var data = (Json.Map)Json.Parse("""{"players":{"7":{"name":"me","userId":4},"8":{"name":"first","userId":0},"9":{"name":"no number"}}}""")!; var pick = new DemoRound { StartTick = 100, ViewTicks = new[] { 400, 500 }, Player = "7" };
        var at = new Installation { SteamFolder = @"C:\my steam", StateFolder = @"C:\my app\bin" }; string Told(DemoRound r) => DemoTest.OwnArguments(at, @"C:\my demos\a.dem", r, data, 64, 900, ("1920", "1080"));
        const string Always = @"play --demo ""C:\my demos\a.dem"" --from 100 --to 900 --rate 64 --game ""C:\my steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe"" --settings ""C:\my app\bin\demo-cs2"" --width 1920 --height 1080";
        Assert.Equal(Always + " --player 4 --view 400 --view 500", Told(pick)); Assert.Equal(Always + " --player 0", Told(pick with { Player = "8", ViewTicks = Array.Empty<int>() })); foreach (string nobody in new[] { "9", "" }) Assert.Equal(Always + " --view 400 --view 500", Told(pick with { Player = nobody }));
        Assert.Contains(" --rate 128.5 ", DemoTest.OwnArguments(at, "a.dem", pick, data, 128.5, 900, ("1", "1")));
    }

    /// <summary>Without the own resolution it is the size that is set in CS Demo Manager, when there is one.</summary>
    [Fact]
    public void Our_own_player_uses_the_size_of_CS_Demo_Manager_when_it_is_wanted()
    {
        using var tmp = new TempFolder(); var at = new Installation { SteamFolder = tmp["steam"], DemoManagerSettings = tmp["settings.json"] }; string video = tmp.Write(@"steam\userdata\1\730\local\cfg\cs2_video.txt", StandIns.Video); (string, string)? own = ("1280", "720"), theirs = ("800", "600");
        Assert.Equal((own, own), (DemoTest.PlayerSize(at, true), DemoTest.PlayerSize(at, false))); tmp.Write("settings.json", StandIns.ManagerSettings); Assert.Equal((own, theirs), (DemoTest.PlayerSize(at, true), DemoTest.PlayerSize(at, false)));
        foreach (string without in new[] { "{ no", "{}", "[]", """{"playback":{"width":0,"height":600}}""", """{"playback":{"width":800}}""" }) { tmp.Write("settings.json", without); Assert.Equal(own, DemoTest.PlayerSize(at, false)); } File.WriteAllText(video, "nothing"); Assert.Null(DemoTest.PlayerSize(at, false)); tmp.Write("settings.json", StandIns.ManagerSettings); Assert.Equal((null, theirs), (DemoTest.PlayerSize(at, true), DemoTest.PlayerSize(at, false)));
    }

    /// <summary>After an update of CS2, HLAE shows its error in the window of CS2 and leaves it open.</summary>
    [Fact]
    public void After_an_error_of_HLAE_the_other_recorder_works_at_once()
    {
        using StandIns pc = WithConfig(); pc.Folder.Write("behavior.txt", "hlae error"); Exception e = Assert.Throws<AggregateException>(() => Record(pc, Video(pc))).InnerException!; Assert.IsType<VideoFailedException>(e); Assert.Contains("HLAE returned an error. After an update of CS2, HLAE often needs one too", e.Message); pc.AssertCleanedUp();
        pc.Folder.Write("behavior.txt", ""); Record(pc, Video(pc) with { Recorder = VideoRecorder.Game }); pc.AssertCleanedUp();
    }

    [Fact]
    public void A_finished_video_is_never_lost()
    {
        using StandIns pc = WithConfig(); string folder = pc.Folder["Jo\u00ebl"]; pc.Folder.Write("behavior.txt", "folder gone"); // its path has an unusual sign, so the work folder is somewhere else
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); Directory.CreateDirectory(folder); var said = new List<string>(); using var stop = new StopSignal("video" + Guid.NewGuid().ToString("N"));
        string message = Assert.IsType<IOException>(Assert.Throws<AggregateException>(() => Alone(() => DemoVideo.Record(pc.At, Video(pc) with { Folder = folder }, stop, new Reporter(m => { said.Add(m.Text); if (m.Text.StartsWith("Recording", StringComparison.Ordinal)) Directory.Delete(folder); })))).InnerException).Message;
        Assert.Contains("The video is finished, but it could not be moved", message); string film = message.Substring(message.IndexOf("still here: ", StringComparison.Ordinal) + 12); Assert.Equal("film", File.ReadAllText(film));
        File.Delete(folder); Assert.Contains("Its video is now here: " + Path.Combine(folder, "clip.mp4"), Alone(() => Assert.Single(EngineChecks.Repair(pc.At, 1)))); Assert.Equal("film", File.ReadAllText(Path.Combine(folder, "clip.mp4"))); Assert.False(File.Exists(film)); pc.AssertCleanedUp();
    }

    /// <summary>The PC was switched off. The files are those that a recording leaves behind then.</summary>
    [Fact]
    public void An_interrupted_recording_is_cleaned_up_at_the_next_start()
    {
        using StandIns pc = WithConfig(); string work = pc.Folder[@"videos\clip (recording)"], picture = Path.Combine(pc.At.Csgo, @"csdm\movie\1\0.tga");
        void Left(string file, int parts) { SafeFile.WriteNew(Path.Combine(work, "id", file), new byte[] { 1 }); SafeFile.WriteNew(Path.Combine(work, "id", "1-sequence", "video.mp4"), new byte[] { 1 }); SafeFile.WriteNew(picture, new byte[] { 1 }); SafeFile.WriteNew(pc.At.RecordingState, Encoding.UTF8.GetBytes(new Json.Map { ["Work"] = work, ["Folder"] = pc.Folder["videos"], ["Name"] = "clip", ["Parts"] = parts, ["Pictures"] = true }.ToText())); }
        string Repaired() => Alone(() => Assert.Single(EngineChecks.Repair(pc.At, 1)));
        Left("sequence-1-tick-1-to-2.mp4", 3); Assert.Contains("Its unfinished files were deleted. The single pictures in", Repaired()); Assert.Empty(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp(); // the parts were not joined
        Left("clip.mp4", 3); Assert.Contains("Its video is now here", Repaired()); Assert.Equal(pc.Folder[@"videos\clip.mp4"], Assert.Single(Directory.GetFileSystemEntries(pc.Folder["videos"]))); pc.AssertCleanedUp();
        Left("sequence-1-tick-1-to-2.mp4", 1); Record(pc, Video(pc) with { Name = "next" }); Assert.Contains(pc.Folder[@"videos\clip (2).mp4"], pc.Log); Assert.Equal(3, Directory.GetFiles(pc.Folder["videos"]).Length); pc.AssertCleanedUp(); // also before the next recording
        // the plugin was still in CS2, and an update has changed the file since then. The user has recorded something later
        Left("sequence-1-tick-1-to-2.mp4", 3); string info = Path.Combine(pc.At.Csgo, "gameinfo.gi"), mine = Path.Combine(pc.At.Csgo, @"movie\mine.wav"); SafeFile.WriteNew(Path.Combine(pc.At.Csgo, @"csdm\bin\server.dll"), new byte[] { 1 }); File.WriteAllText(info, StandIns.Info.Replace("Game\tcsgo\n", "Game\tcsgo/csdm\n\t\t\tGame\tcsgo\n") + "new"); File.WriteAllText(info + ".backup", StandIns.Info);
        SafeFile.WriteNew(mine, new byte[] { 1 }); File.SetLastWriteTimeUtc(pc.At.RecordingState, DateTime.UtcNow.AddHours(-1)); Assert.Contains($"There are newer files in {Path.GetDirectoryName(mine)}", Repaired()); Assert.True(File.Exists(mine)); Assert.Equal(StandIns.Info + "new", File.ReadAllText(info)); Assert.False(Directory.Exists(Path.Combine(pc.At.Csgo, "csdm", "bin"))); Directory.Delete(Path.GetDirectoryName(mine)!, true); File.WriteAllText(info, StandIns.Info);
        // the command still runs without the window
        Left("clip.mp4", 3); using (Process self = Process.GetCurrentProcess()) { var state = (Json.Map)Json.Parse(File.ReadAllText(pc.At.RecordingState))!; state["Process"] = self.Id; state["Started"] = self.StartTime.ToUniversalTime().Ticks.ToString(Numbers.Invariant); File.WriteAllText(pc.At.RecordingState, state.ToText()); Assert.Contains("is not over yet", Repaired()); Assert.Contains("is not over yet", Fails(pc, Video(pc))); state["Started"] = "1"; File.WriteAllText(pc.At.RecordingState, state.ToText()); Assert.Contains("Its video is now here", Repaired()); }
        // the drive for the video was taken out. The next video can be made nevertheless
        Left("clip.mp4", 3); var gone = (Json.Map)Json.Parse(File.ReadAllText(pc.At.RecordingState))!; gone["Folder"] = @"Q:\clips"; gone["Name"] = "clip " + Guid.NewGuid().ToString("N"); File.Move(Path.Combine(work, "id", "clip.mp4"), Path.Combine(work, "id", gone.Text("Name") + ".mp4")); File.WriteAllText(pc.At.RecordingState, gone.ToText()); string saved = Path.Combine(DemoVideo.UsualFolder, gone.Text("Name") + ".mp4");
        try { Assert.Contains($"Its video is now here: {saved}, because it could not be moved to Q:\\clips", Repaired()); Assert.True(File.Exists(saved)); } finally { File.Delete(saved); } pc.AssertCleanedUp();
        // the PC went off while the parts were being joined, so the file with the right name is only half
        string half = "half " + Guid.NewGuid().ToString("N").Substring(0, 6); Left("sequence-1-tick-1-to-2.mp4", 3); File.WriteAllText(Path.Combine(work, "id", "clip.mp4"), "half"); File.WriteAllText(pc.At.RecordingState, File.ReadAllText(pc.At.RecordingState).Replace("\"clip\"", $"\"{half}\"")); File.Move(Path.Combine(work, "id", "clip.mp4"), Path.Combine(work, "id", half + ".mp4")); Assert.Contains("Its unfinished files were deleted", Repaired()); Assert.False(File.Exists(Path.Combine(pc.Folder["videos"], half + ".mp4")));
        // the video was moved to its place just before the PC went off
        Left("sequence-1-tick-1-to-2.mp4", 3); Assert.Contains("Its video was already finished: " + pc.Folder[@"videos\clip.mp4"], Repaired());
        // the plugin alone, for example after a playback in CS Demo Manager itself. The user can also be working with it just now: it has added the plugin a moment ago, or it makes a video of the pictures beside the plugin
        string added = StandIns.Info.Replace("Game\tcsgo\n", "Game\tcsgo/csdm\n\t\t\tGame\tcsgo\n"), program = Path.Combine(pc.At.Csgo, @"csdm\bin\server.dll"); void Untouched() { Assert.Empty(Alone(() => EngineChecks.Repair(pc.At, 1))); Assert.Equal((added, true), (File.ReadAllText(info), File.Exists(program))); }
        SafeFile.WriteNew(program, new byte[] { 1 }); File.WriteAllText(info, added); SafeFile.WriteNew(picture, new byte[] { 1 }); Untouched(); File.SetLastWriteTimeUtc(info, DateTime.UtcNow.AddHours(-1)); Assert.Contains("It was removed", Repaired()); Assert.Equal((StandIns.Info, false, true), (File.ReadAllText(info), File.Exists(program), File.Exists(picture))); SafeFile.WriteNew(program, new byte[] { 1 }); File.WriteAllText(info, added);
        // a recording with this app, whose window was closed by force and opened again while the pictures become a video. Nothing of it is touched
        var kept = new RecordingSettings(pc.At, true); kept.Keep(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(pc.VideoFile)!, @"..\.."))); using (Process self = Process.GetCurrentProcess()) { File.WriteAllText(pc.At.RecordingState, new Json.Map { ["Work"] = work, ["Folder"] = pc.Folder["videos"], ["Name"] = "clip", ["Process"] = self.Id, ["Started"] = self.StartTime.ToUniversalTime().Ticks.ToString(Numbers.Invariant) }.ToText()); Assert.Contains("is not over yet", Repaired()); Assert.True(kept.IsPending); Assert.Equal((added, true, true), (File.ReadAllText(info), File.Exists(program), File.Exists(picture))); }
        File.Delete(pc.At.RecordingState); Assert.Null(kept.Repair()); Directory.Delete(Path.Combine(pc.At.Csgo, "csdm", "movie"), true); File.SetLastWriteTimeUtc(info, DateTime.UtcNow.AddHours(-1)); File.SetAttributes(info, FileAttributes.ReadOnly); Assert.True(File.GetAttributes(info).HasFlag(FileAttributes.ReadOnly));
        Assert.Equal("The plugin of CS Demo Manager was still in CS2. It was removed", Repaired()); Assert.Equal((StandIns.Info, true, false, false), (File.ReadAllText(info), File.GetAttributes(info).HasFlag(FileAttributes.ReadOnly), Directory.Exists(Path.Combine(pc.At.Csgo, "csdm")), File.Exists(info + ".new"))); File.SetAttributes(info, FileAttributes.Normal);
        File.WriteAllText(pc.At.RecordingState, "half"); Assert.Contains("could not be found", Repaired()); Assert.False(File.Exists(pc.At.RecordingState));
    }

    [Fact]
    public void CS2_is_found_in_every_library_of_Steam()
    {
        using var tmp = new TempFolder(); var at = new Installation { SteamFolder = tmp["steam"] }; string usual = Path.Combine(tmp["steam"], "steamapps", "common"); Assert.StartsWith(usual, at.Csgo);
        tmp.Write(@"steam\steamapps\libraryfolders.vdf", $"\"libraryfolders\"\n{{\n\"0\"\n{{\n\"path\"\t\t\"{tmp["steam"].Replace(@"\", @"\\")}\"\n}}\n\"1\"\n{{\n\"path\"\t\t\"{tmp["games"].Replace(@"\", @"\\")}\"\n}}\n}}\n"); Assert.StartsWith(usual, at.Csgo);
        string there = Path.Combine(tmp["games"], "steamapps", "common", "Counter-Strike Global Offensive", "game", "csgo"); Directory.CreateDirectory(there); Assert.Equal(there, at.Csgo); Assert.StartsWith(tmp["games"], at.MapData);
        // CS2 was moved, and its old folder is still there with the cfg files of the user. Steam says which one is right
        string Folders(string first, string second) => $"\"libraryfolders\"\n{{\n\"0\"\n{{\n\"path\"\t\t\"{tmp["steam"].Replace(@"\", @"\\")}\"\n\"apps\"\n{{\n{first}}}\n}}\n\"1\"\n{{\n\"path\"\t\t\"{tmp["games"].Replace(@"\", @"\\")}\"\n\"apps\"\n{{\n{second}}}\n}}\n}}\n";
        string old = Path.Combine(usual, "Counter-Strike Global Offensive", "game", "csgo"), list = Path.Combine(tmp["steam"], "steamapps", "libraryfolders.vdf"); Directory.CreateDirectory(old); Assert.Equal(old, at.Csgo); File.WriteAllText(list, Folders("\"228980\"\t\t\"730\"\n", "\"4465480\"\t\t\"5\"\n\"730\"\t\t\"38\"\n")); Assert.Equal(there, at.Csgo); File.WriteAllText(list, Folders("\"730\"\t\t\"38\"\n", "")); Assert.Equal(old, at.Csgo);
        // the user has chosen another one in CS Demo Manager
        at = at with { DemoManagerSettings = tmp["settings.json"] }; Assert.Equal(old, at.DemoCsgo); void Choose(bool on) => File.WriteAllText(tmp["settings.json"], new Json.Map { ["playback"] = new Json.Map { ["customCs2LocationEnabled"] = on, ["cs2ExecutablePath"] = tmp[@"own\game\bin\win64\cs2.exe"] } }.ToText()); Choose(false); Assert.Equal(old, at.DemoCsgo); Choose(true); Assert.Equal((tmp[@"own\game\csgo"], old), (at.DemoCsgo, at.Csgo));
    }

    // ---------- Leetify ----------

    [Theory]
    [InlineData(200, "{\"tag_name\":\"v9.1.0\"}", "9.1.0")]
    [InlineData(403, "", "GitHub answered with the error 403")]
    [InlineData(200, "<html>", "could not be read")]
    public async Task GitHub_is_asked_for_the_newest_release(int code, string text, string expected)
    {
        using var server = new HttpListener(); int port = 41000 + (Process.GetCurrentProcess().Id + code + text.Length) % 8000; server.Prefixes.Add($"http://127.0.0.1:{port}/"); server.Start();
        Task answer = Task.Run(async () => { HttpListenerContext c = await server.GetContextAsync(); c.Response.StatusCode = code; byte[] bytes = Encoding.UTF8.GetBytes(text); c.Response.OutputStream.Write(bytes, 0, bytes.Length); c.Response.Close(); });
        string said; try { said = (await Updates.Newest($"http://127.0.0.1:{port}/")).Version.ToString(); } catch (InvalidOperationException e) { said = e.Message; } await answer; Assert.Contains(expected, said);
    }

    [Fact]
    public async Task Leetify_is_asked_with_the_key_and_every_refusal_is_explained()
    {
        using var server = new HttpListener(); int port = 20000 + Process.GetCurrentProcess().Id % 20000; server.Prefixes.Add($"http://127.0.0.1:{port}/"); server.Start(); int asked = 0;
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                HttpListenerContext c; try { c = await server.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                asked++; string key = c.Request.Headers["Authorization"] ?? ""; c.Response.StatusCode = key switch { "Bearer good" => 200, "Bearer busy" => 429, "Bearer none" => 404, "Bearer broken" => 500, _ => 401 }; if (key == "Bearer busy") c.Response.AddHeader("Retry-After", "7");
                byte[] text = Encoding.UTF8.GetBytes(c.Request.RawUrl == "/v3/profile/matches?steam64_id=76561190000000001" ? "[{\"id\":\"m\",\"finished_at\":\"2026-12-20T20:00:00.000Z\",\"map_name\":\"de_nuke\",\"team_scores\":[{\"score\":13},{\"score\":5}],\"stats\":[{\"smoke_thrown\":9}]}]" : "?"); c.Response.OutputStream.Write(text, 0, text.Length); c.Response.Close();
            }
        });
        using var leetify = new Leetify($"http://127.0.0.1:{port}"); Task<IReadOnlyList<LeetifyMatch>> Ask(string key) => leetify.Matches(key, "76561190000000001", CancellationToken.None);
        Assert.Equal(("de_nuke", 18, 9), ((await Ask("good"))[0].Map, (await Ask("good"))[0].Rounds, (await Ask("good"))[0].Grenades)); Assert.Equal(1, asked); // it is not asked again
        foreach ((string key, string says) in new[] { ("bad", "does not accept"), ("busy", "in 7 seconds"), ("none", "no public profile"), ("broken", "error 500"), ("a\nb", "cannot be in a key") }) Assert.Contains(says, (await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(key))).Message);
        server.Stop(); using var nobody = new Leetify("http://127.0.0.1:9"); Assert.Contains("cannot be reached", (await Assert.ThrowsAsync<InvalidOperationException>(() => nobody.Matches("good", "1", CancellationToken.None))).Message);
        string hidden = Leetify.Hide("my key"); Assert.DoesNotContain("my key", hidden); Assert.Equal("my key", Leetify.Show(hidden)); Assert.Equal("", Leetify.Show("bm90IG1pbmU=")); Assert.Equal("", Leetify.Show("?")); Assert.Equal("", Leetify.Hide(""));
    }
}
