using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); DemoMatch match = library.Read(demo, CancellationToken.None); Assert.NotEmpty(match.Rounds); Assert.Same(match, library.Known(demo));
        var again = new DemoLibrary(pc.At); Assert.Equal(match.Rounds.Count, again.Known(demo)!.Rounds.Count); File.AppendAllText(demo, "changed"); Assert.Null(again.Known(demo));
        File.WriteAllText(Path.Combine(pc.At.StateFolder, "demos.json"), "{ damaged"); Assert.Null(new DemoLibrary(pc.At).Known(demo));
        using var stop = new CancellationTokenSource(); stop.Cancel(); Assert.ThrowsAny<OperationCanceledException>(() => new DemoLibrary(pc.At).Read(demo, stop.Token));
    }

    [Fact]
    public void The_map_is_in_the_head_of_a_demo()
    {
        // how it is in a real demo: the field number, the length, the name, and right after it the number of the next field
        File.WriteAllBytes(tmp["a.dem"], Encoding.ASCII.GetBytes("PBDEMS2\0\x0f\0\0\0\x20\0\0\0\"\rSourceTV Demo*\tde_mirage2!/opt/srcds/cs2/csgo_v2000228/csgo8")); Assert.Equal("de_mirage", DemoLibrary.MapOf(tmp["a.dem"]));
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
        using StandIns pc = WithConfig(); Assert.Equal(new[] { "autoexec.cfg", "zoom.cfg" }, DemoVideo.ConfigFiles(pc.At)); string cfg = Path.GetDirectoryName(pc.VideoFile)!; Assert.Contains("HUD were not found", DemoVideo.OwnSettingsNote(pc.At));
        File.WriteAllText(Path.Combine(cfg, "cs2_user_convars_0_slot0.vcfg"), "\"cl_crosshairsize$0\"\t\"1.5\"\n\"sensitivity$0\"\t\"9\"\n"); File.WriteAllText(Path.Combine(cfg, "cs2_machine_convars.vcfg"), "\"hud_scaling$1\"\t\"0.9\"\n"); Assert.StartsWith("Your graphics, crosshair, viewmodel and HUD are always used.", DemoVideo.OwnSettingsNote(pc.At));
        Assert.Equal(pc.Folder[@"videos\clip.mp4"], Record(pc, Video(pc))); Assert.Equal("film", File.ReadAllText(pc.Folder[@"videos\clip.mp4"])); Assert.Single(Directory.GetFileSystemEntries(pc.Folder["videos"])); // nothing else is left there
        string config = File.ReadAllText(pc.Folder["video.json"]); Assert.Contains("cl_crosshairsize 1.5\\nhud_scaling 0.9\\nexec autoexec\\nvolume 1", config); Assert.DoesNotContain("sensitivity", config); Assert.Contains("\"recordingSystem\":\"HLAE\"", config.Replace(" ", ""));
        Assert.Contains("\"setting.defaultres\" \"1920\"", File.ReadAllText(pc.Folder["graphics-in-use.txt"])); Assert.Contains("Using your graphics settings and 2 of your settings", pc.Log); Assert.Contains("Recording 1 sequence", pc.Log); Assert.Contains("Converting", pc.Log); Assert.Contains("Text: Saved as " + pc.Folder[@"videos\clip.mp4"], pc.Log); Assert.DoesNotContain("Video generated", pc.Log); pc.AssertCleanedUp();
        Assert.Equal(pc.Folder[@"videos\clip (2).mp4"], Record(pc, Video(pc) with { Parts = new[] { (100, 200), (300, 400) }, Recorder = VideoRecorder.Game })); Assert.Equal("joined film", File.ReadAllText(pc.Folder[@"videos\clip (2).mp4"])); Assert.Contains("\"recordingSystem\":\"CS\"", File.ReadAllText(pc.Folder["video.json"]).Replace(" ", "")); pc.AssertCleanedUp();
    }

    [Fact]
    public void A_video_that_failed_is_never_called_ready()
    {
        using StandIns pc = WithConfig(); pc.Folder.Write("behavior.txt", "no film"); string said = Fails(pc, Video(pc)); Assert.Contains("could not make the video: An error occurred while running FFmpeg. You can also try to record with CS2 itself", said); Assert.DoesNotContain("frame=", said);
        Assert.Empty(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp(); // half a film was there
        pc.Folder.Write("behavior.txt", "stuck"); Assert.Contains("Nothing happened for", Fails(pc, Video(pc) with { Name = "stuck" })); Assert.Empty(Directory.GetFileSystemEntries(pc.Folder["videos"])); pc.AssertCleanedUp();
        pc.Folder.Write("behavior.txt", ""); VideoRequest ok = Video(pc);
        foreach ((VideoRequest r, string says) in new[] { (ok with { ConfigFile = "gone.cfg" }, "is not in the cfg folder"), (ok with { Width = 1921 }, "even numbers"), (ok with { Width = 100 }, "at least 800 x 600"), (ok with { Parts = Array.Empty<(int, int)>() }, "nothing to record"), (ok with { DemoFile = pc.Folder["gone.dem"] }, "Not found"), (ok with { DemoFile = "C:\\d\u00e9mos\\a.dem" }, "plain Latin letters"), (ok with { Parts = new[] { (1, 64 * 3_000_000) }, Recorder = VideoRecorder.Game }, "Record with HLAE") }) Assert.Contains(says, Fails(pc, r));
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

    [Fact]
    public void An_interrupted_recording_is_repaired_at_the_next_start()
    {
        using StandIns pc = WithConfig(); VideoSettings v = VideoSettings.OfDemoManager(pc.At); string file = pc.At.RecordingSettings; Assert.False(File.Exists(file)); Assert.Null(v.Repair());
        v.Keep(); SafeFile.WriteNew(file, new byte[] { 1 }); Assert.Contains("still have to be put back", Fails(pc, Video(pc))); Assert.Contains("video settings of CS Demo Manager from before it were put back", Alone(() => Assert.Single(EngineChecks.Repair(pc.At, 1)))); Assert.False(File.Exists(file)); Assert.False(v.IsPending); // there was none before
        File.WriteAllText(file, "from before"); v.Keep(); File.WriteAllText(file, "video"); Assert.True(v.Restore()); Assert.Equal("from before", File.ReadAllText(file)); File.Delete(file);
    }

    // ---------- Leetify ----------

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
