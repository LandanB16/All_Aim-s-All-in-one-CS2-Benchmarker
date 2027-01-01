using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

public sealed class PlanTests : IDisposable
{
    readonly TempFolder tmp = new();
    public void Dispose() => tmp.Dispose();

    BenchOptions Options => new() { Dust2 = true, Demo = true, HwInfoAtEnd = true, Details = true, OwnResolution = true, Label = "plan test", Runs = 2, Width = "1280", Height = "720", DemoFile = tmp.Write("a b.dem", "x") };
    static string Show(IEnumerable<PlanStep> plan) => string.Join(", ", plan.Select(s => $"{s.Test} {(s.HwInfo ? "HWiNFO64" : "Scored")} {s.Units}"));

    [Fact]
    public void HWiNFO64_is_always_last()
    {
        List<PlanStep> plan = BenchPlan.Make(Options, tmp.Path);
        Assert.Equal("Dust2 Scored 3, Demo Scored 3, Dust2 HWiNFO64 1, Demo HWiNFO64 1", Show(plan));
        Assert.Equal((1280, 720, 2, true, false), (plan[0].Request.Width, plan[0].Request.Height, plan[0].Request.Runs, plan[0].Request.Details, plan[0].Request.HwInfoOnly));
        Assert.Equal((true, false, true), (plan[3].Request.HwInfoOnly, plan[3].Request.Details, plan[3].Request.OwnResolution));
        Assert.Equal(495, plan[0].Seconds); Assert.Empty(BenchPlan.Problems(Options, tmp.Path));
        Assert.Equal("Dust2 HWiNFO64 1, Demo HWiNFO64 1", Show(BenchPlan.Make(Options with { HwInfoOnly = true }, tmp.Path)));
        Assert.Equal("Dust2 Scored 2", Show(BenchPlan.Make(Options with { HwInfoAtEnd = false, Details = false, Demo = false }, tmp.Path)));
        Assert.Empty(BenchPlan.Make(Options with { Dust2 = false, Demo = false }, tmp.Path));
    }

    [Fact]
    public void A_request_survives_the_way_to_the_engine()
    {
        foreach (PlanStep s in BenchPlan.Make(Options with { Label = "a b-c_\u00FC" }, tmp.Path)) Assert.Equal(s.Request, EngineRequest.Parse(s.Request.ToText()));
        string good = new EngineRequest { Root = "r", Label = "x" }.ToText();
        foreach (string bad in new[] { good.Replace("Dust2", "Mirage"), good.Replace("Dust2", "7"), good.Replace("\"Runs\": 3", "\"Runs\": 0"), good.Replace("\"Runs\": 3", "\"Runs\": 11") }) { Assert.NotEqual(good, bad); Assert.Throws<FormatException>(() => EngineRequest.Parse(bad)); }
        Assert.Throws<FormatException>(() => EngineRequest.Parse("{}")); Assert.Throws<FormatException>(() => EngineRequest.Parse("[]"));
    }

    [Fact]
    public void Our_own_tools_reach_the_engine()
    {
        OwnTools own = new() { Latency = true, Demos = true }; Assert.All(BenchPlan.Make(Options with { Tools = own }, tmp.Path), s => Assert.Equal(own, EngineRequest.Parse(s.Request.ToText()).Tools)); Assert.Equal(("cs2-latency", "LatencyMon"), (own.LatencyProgram, new OwnTools().LatencyProgram)); Assert.Equal(("cs2-demo", "CS Demo Manager"), (own.DemoProgram, new OwnTools().DemoProgram));
        Assert.Equal("Dust2, HWiNFO64 run (not scored)", BenchPlan.Make(Options, tmp.Path)[2].Title); own = own with { Sensors = true }; Assert.Equal(new[] { "Dust2, scored runs", "Demo, scored runs", "Dust2, cs2-sensors run (not scored)", "Demo, cs2-sensors run (not scored)" }, BenchPlan.Make(Options with { Tools = own }, tmp.Path).Select(s => s.Title)); Assert.Equal(("cs2-sensors", "HWiNFO64"), (own.SensorProgram, new OwnTools().SensorProgram));
        foreach (OwnTools one in new[] { new OwnTools { Latency = true }, new OwnTools { Sensors = true }, new OwnTools { Frames = true }, new OwnTools { Demos = true } }) { Assert.NotEqual(new OwnTools(), one); Assert.Equal(one, EngineRequest.Parse(new EngineRequest { Tools = one }.ToText()).Tools); Assert.Equal(one, AppSettings.Parse(new AppSettings { Tools = one }.ToText()).Tools); }
    }

    [Fact]
    public void The_power_plan_of_the_tests_is_off_until_the_user_wants_it()
    {
        Assert.Equal((1, 1, 3), (AppSettings.Parse("{}").LatencyRuns, AppSettings.Parse("""{"LatencyRuns":9}""").LatencyRuns, AppSettings.Parse(new AppSettings { LatencyRuns = 3 }.ToText()).LatencyRuns)); PlanStep more = BenchPlan.Make(Options with { LatencyRuns = 3 }, tmp.Path)[0]; Assert.Equal((Options.Runs + 3, 3), (more.Units, EngineRequest.Parse(more.Request.ToText()).LatencyRuns));
        Assert.False(AppSettings.Parse("{}").HighPower); Assert.True(AppSettings.Parse(new AppSettings { HighPower = true }.ToText()).HighPower);
        foreach (bool on in new[] { false, true }) Assert.All(BenchPlan.Make(Options with { HighPower = on }, tmp.Path), s => Assert.Equal(on, EngineRequest.Parse(s.Request.ToText()).HighPower));
    }

    [Fact]
    public void A_warm_up_run_is_one_more_start_of_Dust2_only()
    {
        using var tmp = new TempFolder(); BenchOptions both = Options with { Dust2 = true, Demo = true, Runs = 3, Details = false, HwInfoAtEnd = true, HwInfoOnly = false };
        int[] Units(BenchOptions o) => BenchPlan.Make(o, tmp.Path).Select(s => s.Units).ToArray(); Assert.Equal(new[] { 3, 3, 1, 1 }, Units(both)); Assert.Equal(new[] { 4, 3, 1, 1 }, Units(both with { WarmUp = true }));
        Assert.Equal(new[] { true, false, false, false }, BenchPlan.Make(both with { WarmUp = true }, tmp.Path).Select(s => EngineRequest.Parse(s.Request.ToText()).WarmUp)); Assert.False(AppSettings.Parse("{}").Testing.WarmUp); Assert.True(AppSettings.Parse(new AppSettings { Testing = new LastTest { WarmUp = true } }.ToText()).Testing.WarmUp);
    }

    [Fact]
    public void The_apps_that_were_closed_last_are_remembered_and_hiding_is_off_at_first()
    {
        Assert.False(AppSettings.Parse("{}").Background.Hide); AppChoice first = new AppChoice().With(true, new Dictionary<string, bool> { ["Discord"] = false, ["chrome"] = true });
        AppChoice read = AppSettings.Parse(new AppSettings { Background = first }.ToText()).Background; Assert.True(read.Hide); Assert.False(read.Apps["discord"]); Assert.True(read.Apps["Chrome"]);
        AppChoice next = read.With(false, new Dictionary<string, bool> { ["Discord"] = true }); Assert.True(next.Apps["Discord"]); Assert.True(next.Apps["chrome"]); Assert.False(next.Hide); // chrome does not run today
    }

    [Fact]
    public void A_note_belongs_to_a_set_and_can_be_found()
    {
        using var tmp = new TempFolder(); Assert.Equal("", SetNote.Read(tmp.Path, TestKind.Dust2, "a b")); SetNote.Write(tmp.Path, TestKind.Dust2, "a b", " new driver\r\n591.86 "); Assert.Equal("new driver  591.86", SetNote.Read(tmp.Path, TestKind.Dust2, "a b")); Assert.Equal("", SetNote.Read(tmp.Path, TestKind.Demo, "a b"));
        SetNote.Write(tmp.Path, TestKind.Dust2, "a b", new string('x', 500)); Assert.Equal(SetNote.Longest, SetNote.Read(tmp.Path, TestKind.Dust2, "a b").Length); SetNote.Write(tmp.Path, TestKind.Dust2, "a b", "  "); Assert.Empty(System.IO.Directory.GetFiles(BenchPlan.Folder(tmp.Path, TestKind.Dust2, "a b")));
        Assert.True(SetNote.Fits("", "x", "")); Assert.True(SetNote.Fits("DRIVER base", "baseline", "new driver")); Assert.False(SetNote.Fits("driver bios", "baseline", "new driver"));
    }

    [Fact]
    public void A_deleted_set_leaves_the_results_and_keeps_its_numbers_in_its_folder()
    {
        using var tmp = new TempFolder(); string file = BenchPlan.ResultsFile(tmp.Path, TestKind.Dust2); System.IO.File.WriteAllLines(file, new[] { "Label,Run,Date,AvgFps", "old one,1,2026-12-27T10:00:00,300", "other,1,2026-12-27T11:00:00,310", "old one,2,2026-12-27T10:03:00,301" });
        SetNote.Write(tmp.Path, TestKind.Dust2, "old one", "stock"); string folder = BenchPlan.Folder(tmp.Path, TestKind.Dust2, "old one"); Assert.Contains("no results named", ResultFile.Remove(tmp.Path, TestKind.Dust2, "nobody"));
        Assert.Null(ResultFile.Remove(tmp.Path, TestKind.Dust2, "OLD ONE")); Assert.Equal(new[] { "other" }, CsvTable.Read(file).Rows.Select(r => r["Label"])); Assert.False(System.IO.File.Exists(file + ".new"));
        CsvTable kept = CsvTable.Read(System.IO.Path.Combine(folder, ResultFile.DeletedRows)); Assert.Equal(new[] { "300", "301" }, kept.Rows.Select(r => r["AvgFps"])); Assert.Equal(new[] { "Label", "Run", "Date", "AvgFps" }, kept.Columns); Assert.Equal("stock", SetNote.Read(tmp.Path, TestKind.Dust2, "old one")); // the folder is the caller's to move
        Assert.Null(ResultFile.Remove(tmp.Path, TestKind.Dust2, "other")); Assert.Empty(CsvTable.ReadIfThere(file).Rows); Assert.Empty(ResultFile.Labels(CsvTable.ReadIfThere(file))); // a set without a folder, and the last one
    }

    [Fact]
    public void A_set_can_get_another_name()
    {
        using var tmp = new TempFolder(); string file = BenchPlan.ResultsFile(tmp.Path, TestKind.Dust2); System.IO.File.WriteAllLines(file, new[] { "Label,Run,Date,AvgFps", "old one,1,2026-12-27T10:00:00,300", "other,1,2026-12-27T11:00:00,310", "old one,2,2026-12-27T10:03:00,301" });
        SetNote.Write(tmp.Path, TestKind.Dust2, "old one", "stock"); SetNote.Write(tmp.Path, TestKind.Dust2, "left", "a folder without results"); string? To(string name) => ResultFile.Rename(tmp.Path, TestKind.Dust2, "old one", name);
        Assert.StartsWith("The name must start", To("a/b")); Assert.Contains("already used", To("OTHER")); Assert.Contains("already used", To("left")); Assert.Equal("stock", SetNote.Read(tmp.Path, TestKind.Dust2, "old one")); Assert.Contains("no results named", ResultFile.Rename(tmp.Path, TestKind.Dust2, "nobody", "x"));
        Assert.Null(To("new one")); Assert.Equal(new[] { "new one", "other", "new one" }, CsvTable.Read(file).Rows.Select(r => r["Label"])); Assert.Equal("stock", SetNote.Read(tmp.Path, TestKind.Dust2, "new one")); Assert.False(System.IO.Directory.Exists(BenchPlan.Folder(tmp.Path, TestKind.Dust2, "old one"))); Assert.False(System.IO.File.Exists(file + ".new"));
        Assert.Null(ResultFile.Rename(tmp.Path, TestKind.Dust2, "new one", "new_one")); Assert.Equal("stock", SetNote.Read(tmp.Path, TestKind.Dust2, "new_one")); // the folder is the same
        var s = new AppSettings(); s.Colors["Dust2|old one"] = "#112233"; s.Views.Add(new SavedView("v", new GraphSetup(), TestKind.Dust2, new[] { "Dust2|old one|1", "Dust2|old one more|1" })); s.Renamed(TestKind.Dust2, "old one", "new"); Assert.Equal("#112233", s.Colors["Dust2|new"]); Assert.Single(s.Colors); Assert.Equal(new[] { "Dust2|new|1", "Dust2|old one more|1" }, s.Views[0].Runs);
    }

    [Fact]
    public void A_comparison_can_be_copied_as_text()
    {
        string text = Comparison.ToText("baseline, then tuned", new[] { "tuned is faster", "", null, "two\nlines" }, new[] { new ComparedValue("Average FPS", "", 300, 330, "Better"), new ComparedValue("Latency", "ms", 2.5, null, "") }); string[] lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
        Assert.Equal(new[] { "baseline, then tuned", "tuned is faster", "two", "lines", "" }, lines.Take(5)); Assert.Matches(@"^Average FPS +300\S* +330\S* +\+10\.0% +Better$", lines[6]); Assert.Matches(@"^Latency \(ms\) +2\.5\d* +-$", lines[7]); Assert.Equal(lines[5].IndexOf("Result"), lines[6].IndexOf("Better"));
    }

    [Fact]
    public void A_newer_release_is_known()
    {
        Release r = Release.Read("{\"tag_name\":\"v3.0.10\",\"name\":\"x\"}"); Assert.True(r.IsAbove(new Version(3, 0, 2, 0))); Assert.False(r.IsAbove(new Version(3, 0, 10, 0))); Assert.Equal("Version 3.0.10 is there. You have 3.0.2.", r.Compare(new Version(3, 0, 2, 0)));
        Assert.Equal("You have the newest version.", r.Compare(new Version(3, 0, 10, 0))); Assert.StartsWith("You have a newer version", r.Compare(new Version(3, 1, 0, 0))); foreach (string bad in new[] { "{}", "[]", "{\"tag_name\":\"latest\"}", "x" }) Assert.Throws<FormatException>(() => Release.Read(bad));
    }

    [Fact]
    public void Requests_and_settings_from_before_our_own_tools_use_none()
    {
        static string Without(string text) { var m = (Json.Map)Json.Parse(text)!; Assert.True(m.Has("Tools")); m.Remove("Tools"); return m.ToText(); }
        var request = new EngineRequest { Root = "r", Label = "x", Details = true }; Assert.Equal(request, EngineRequest.Parse(Without(request.ToText()))); Assert.False(request.Tools.Latency);
        AppSettings s = AppSettings.Parse(Without(new AppSettings { AnimatedSky = false }.ToText())); Assert.Equal((false, new OwnTools()), (s.AnimatedSky, s.Tools)); Assert.Equal(new OwnTools(), AppSettings.Parse("{\"Tools\":{\"Latency\":\"yes\",\"Sensors\":1}}").Tools); Assert.Equal(new OwnTools(), AppSettings.Parse("{\"Tools\":true}").Tools);
    }

    [Fact]
    public void What_is_wrong_is_found_before_the_test()
    {
        int Count(BenchOptions o) => BenchPlan.Problems(o, tmp.Path).Count;
        BenchOptions dust2 = Options with { Demo = false };
        Assert.Equal(2, Count(dust2 with { Label = "bad\"name", Width = "abc" })); Assert.Equal(2, Count(dust2 with { Label = "-name", Width = "640", Height = "400" }));
        Assert.Equal(1, Count(Options with { Dust2 = false, Label = "Dust2_x" })); Assert.Equal(1, Count(Options with { DemoFile = tmp["none.dem"] }));
        Assert.Equal(1, Count(dust2 with { Runs = 0 })); Assert.Equal(1, Count(dust2 with { Runs = 11 }));
        Assert.Equal(1, Count(dust2 with { Dust2 = false })); Assert.Equal(1, Count(dust2 with { Label = "" })); Assert.Equal(1, Count(dust2 with { Label = "x\n" }));
    }

    [Fact]
    public void A_name_can_only_be_used_once()
    {
        tmp.Write("dust2_plan_test/run1.csv", "");
        Assert.Contains("already used for Dust2", Assert.Single(BenchPlan.Problems(Options, tmp.Path)));
        Assert.Empty(BenchPlan.Problems(Options with { HwInfoOnly = true }, tmp.Path)); // can be added to an earlier test
        Directory.Delete(tmp["dust2_plan_test"], true); Assert.Empty(BenchPlan.Problems(Options, tmp.Path));
        tmp.Write("dust2_results.csv", "Label,Run\nPLAN_test,1\n"); Assert.Contains("already used for Dust2", Assert.Single(BenchPlan.Problems(Options, tmp.Path))); // the folder was deleted, the results were not
        using (new FileStream(tmp["dust2_results.csv"], FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Empty(BenchPlan.Problems(Options, tmp.Path));
        File.Delete(tmp["dust2_results.csv"]); tmp.Write("dust2_plan_test/hwinfo.csv", ""); Assert.Single(BenchPlan.Problems(Options with { HwInfoOnly = true }, tmp.Path));
    }

    // ---------- the map's log, with lines copied from real runs ----------

    const string Warm = "12/25 07:34:20 DISALLOWED WORKSHOP CONVAR: cl_disable_postprocessing", Go = "12/25 07:34:23 [VProf] VProfLite started.", Stop = "12/25 07:36:32 [VProf] VProfLite stopped.";

    [Fact]
    public void Steps_come_in_order_and_the_line_from_loading_does_not_count()
    {
        var steps = new RunSteps();
        Assert.Equal(new[] { RunStep.None, RunStep.Match, RunStep.Flight, RunStep.None, RunStep.End }, new[] { Warm, Go, Warm, Warm, Stop }.Select(steps.Read));
        Assert.Throws<SpoiledRunException>(() => new RunSteps().Read("12/25 07:25:44 ChangeGameUIState: CSGO_GAME_UI_STATE_INGAME -> CSGO_GAME_UI_STATE_PAUSEMENU"));
        Assert.Equal("2560x1440", ConsoleLog.RenderSize(new[] { "x", "[RenderPipelineCsgo] RT 2560x1440 RGBA8888  : 1 Bytes", "[RenderPipelineCsgo] RT 1280x720 R16F  : 1 Bytes" })); Assert.Equal("unknown", ConsoleLog.RenderSize(new[] { "x" }));
    }

    [Fact]
    public void The_log_reader_waits_for_complete_lines()
    {
        string file = tmp.Write("console.log", "old\r\n"); var reader = new LogReader(file);
        byte[] text = System.Text.Encoding.UTF8.GetBytes("one\r\nt\u00FCw"); int half = Array.IndexOf(text, (byte)0xC3) + 1; // cut in the middle of a letter
        void Append(byte[] b, int from, int to) { using var s = new FileStream(file, FileMode.Append); s.Write(b, from, to - from); }
        Append(text, 0, half); Assert.Equal(new[] { "one" }, reader.ReadNew());
        Append(text, half, text.Length); Assert.Empty(reader.ReadNew());
        Append(new[] { (byte)'\n' }, 0, 1); Assert.Equal(new[] { "t\u00FCw" }, reader.ReadNew());
        Assert.Equal(new[] { "one", "t\u00FCw" }, reader.Lines); Assert.Empty(new LogReader(tmp["none.log"]).ReadNew());
    }

    [Fact]
    public void The_timing_table_of_CS2_is_read()
    {
        List<VProfPart> v = VProfPart.Parse(new[] { "[VProf]          FrameTotal   1.09   2.95   109244   1.09   2.95     3.38   4.34      119   3.38   4.34", "[VProf]   Server Simulation   0.07   1.22     7614   0.97   1.46     1.37   1.90      119   1.37   1.90", "[VProf] FPS: Avg=918.2, P1=338.7" });
        Assert.Equal(2, v.Count); Assert.Equal(new VProfPart("Server Simulation", 0.07, 1.22, 7614, 0.97), v[1]); Assert.Equal("0.97", VProfPart.ToTable(v).Rows[1]["ActiveAvgMs"]);
    }

    // ---------- hands on the mouse and keyboard (time in ms, distance in counts) ----------

    [Fact]
    public void One_movement_is_forgiven_and_the_second_is_not()
    {
        var c = new InputCounter(0); c.Move(200, 90); c.Press(900); Assert.Equal((0, 0), (c.Moves, c.Presses)); // the click on Start does not count
        c.Move(2000, 2); c.Move(2500, 2); Assert.Equal(0, c.Moves); // trembling
        Assert.True(c.Move(4000, 9)); Assert.False(c.Move(4900, 9)); c.Move(5800, 9); Assert.Equal((1, false), (c.Moves, c.Exceeded));
        c.Move(6900, 9); Assert.Equal((2, true), (c.Moves, c.Exceeded));
        c = new InputCounter(0); c.Press(1500); Assert.True(c.Exceeded);
        c = new InputCounter(0); for (int i = 100; i <= 10100; i += 100) c.Move(i, 9); Assert.Equal(1, c.Moves); // hands that never rest are noticed after 10 s
    }

    [Theory]
    [InlineData(0, 1, "Any mouse movement")]
    [InlineData(1, 2, "One small mouse movement is forgiven")]
    [InlineData(3, 4, "3 small mouse movements are forgiven")]
    [InlineData(InputCounter.AnyMovement, 0, "Mouse movements are only noted")]
    public void How_many_movements_are_forgiven_can_be_chosen(int forgiven, int ends, string rule)
    {
        var c = new InputCounter(0, forgiven); for (int i = 1; i <= 6; i++) { c.Move(2000 * i, 9); Assert.Equal((i, ends > 0 && i >= ends), (c.Moves, c.Exceeded)); }
        c = new InputCounter(0, forgiven); c.Press(1500); Assert.True(c.Exceeded); Assert.StartsWith(rule, InputCounter.Rule(forgiven)); Assert.Equal(forgiven, AppSettings.Parse(new AppSettings { Forgiven = forgiven }.ToText()).Forgiven);
    }

    [Fact]
    public void A_forgiven_movement_says_what_is_left()
    {
        Assert.Equal("The mouse was moved. One more movement, or any key or click, ends the test.", InputCounter.Moved(1, 1)); Assert.Equal("The mouse was moved 2 times. 1 more is forgiven. Any key or click ends the test.", InputCounter.Moved(2, 3)); Assert.StartsWith("The mouse was moved 3 times. One more movement", InputCounter.Moved(3, 3)); Assert.Equal("The mouse was moved 5 times. Any key or click ends the test.", InputCounter.Moved(5, InputCounter.AnyMovement));
        foreach (string wrong in new[] { "2", "-7", "0.5", "\"1\"" }) Assert.Equal(1, AppSettings.Parse($"{{\"Forgiven\":{wrong}}}").Forgiven); Assert.True(AppSettings.Parse("{}").EndSound); Assert.False(AppSettings.Parse(new AppSettings { EndSound = false }.ToText()).EndSound);
    }

    // ---------- the folder of the results and the file with the settings ----------

    [Fact]
    public void Results_are_copied_to_another_folder_and_the_old_ones_stay()
    {
        string home = tmp["app"], to = Path.Combine(tmp.Path, "drive", "my results"); Directory.CreateDirectory(Path.Combine(home, "bin")); Directory.CreateDirectory(to);
        foreach (string f in new[] { "results.csv", "dust2_results.csv", AppSettings.FileName, "dust2_a/run1.csv", "dust2_a/deep/x.txt", "b/hwinfo-summary.csv", "docs/readme.md", "bin/run1.csv", "CS2 Benchmark.exe" }) tmp.Write("app/" + f, f);
        Assert.Equal(home, ResultsHome.Of(home, out string? problem)); Assert.Null(problem); Assert.Null(ResultsHome.Problem(home, home, to)); Assert.Equal(6, ResultsHome.Copy(home, to)); ResultsHome.Use(home, to); Assert.Equal(to, ResultsHome.Of(home, out problem)); Assert.Null(problem);
        Assert.Equal(new[] { "b/hwinfo-summary.csv", AppSettings.FileName, "dust2_a/deep/x.txt", "dust2_a/run1.csv", "dust2_results.csv", "results.csv" }.OrderBy(f => f, StringComparer.Ordinal), Directory.GetFiles(to, "*", SearchOption.AllDirectories).Select(f => f.Substring(to.Length + 1).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal));
        Assert.True(File.Exists(Path.Combine(home, "dust2_a", "run1.csv"))); Assert.Throws<InvalidOperationException>(() => ResultsHome.Copy(home, to)); // nothing is mixed or replaced
        Assert.Contains("already in this folder", ResultsHome.Problem(to, home, to)); Assert.Contains("belongs to", ResultsHome.Problem(home, home, Path.Combine(home, "bin"))); Assert.Contains("belongs to", ResultsHome.Problem(home, home, Path.Combine(home, "dust2_a"))); Assert.Contains("Nothing can be saved", ResultsHome.Problem(home, home, tmp["not there"]));
        Directory.Move(to, to + "2"); Assert.Equal(home, ResultsHome.Of(home, out problem)); Assert.Contains("was not found", problem); Assert.True(File.Exists(ResultsHome.File(home))); // the drive can come back
        Directory.Move(to + "2", to); Assert.Equal(to, ResultsHome.Of(home, out _)); ResultsHome.Use(home, home); Assert.False(File.Exists(ResultsHome.File(home)));
    }

    [Fact]
    public void Settings_go_to_another_PC_without_what_belongs_to_this_one()
    {
        AppSettings mine = AppSettings.Parse("""{"AnimatedSky":false,"LeetifyKey":"secret","WindowWidth":900,"Forgiven":3,"HighPower":true,"Recording":{"Fps":120,"Folder":"D:\\mine"},"Testing":{"Player":"765","File":"C:\\a.dem"},"Colors":{"Dust2|a":"#112233"},"Views":[{"Name":"v","Test":"Dust2","Runs":[]}]}"""); string text = SettingsFile.Export(mine);
        foreach (string gone in new[] { "secret", "LeetifyKey", "765", "a.dem", "mine", "WindowWidth" }) Assert.DoesNotContain(gone, text);
        AppSettings other = SettingsFile.Import(AppSettings.Parse("""{"LeetifyKey":"theirs","WindowWidth":1200,"Recording":{"Fps":60,"Folder":"E:\\theirs"},"Testing":{"Player":"111"}}"""), text);
        Assert.Equal((false, 3, true, "theirs", 1200.0, "111", "#112233", "v"), (other.AnimatedSky, other.Forgiven, other.HighPower, other.LeetifyKey, other.WindowWidth, other.Testing.Player, other.Colors["Dust2|a"], other.Views.Single().Name)); Assert.Equal((120.0, @"E:\theirs"), (other.Recording!.Number("Fps"), other.Recording.Text("Folder")));
        foreach (string wrong in new[] { "", "[]", "{}", "{\"a\":1}", "no json" }) Assert.Throws<FormatException>(() => SettingsFile.Import(mine, wrong));
    }

    // ---------- demo rounds, 64 ticks a second ----------

    /// <summary>1 pistol, 2 long but the own player dies early, 3 shorter but survived, 4 one-sided and longest.</summary>
    static Json.Map Game(params (int, string, string, int)[] rounds) => (Json.Map)Json.Parse($$"""
        { "tickrate": 64, "players": { "76561198000000011": { "name": "me" }, "76561198000000022": { "name": "other" } },
          "rounds": [{{string.Join(",", rounds.Select(q => $$"""{"number":{{q.Item1}},"freezeTimeEndTick":{{q.Item1 * 10000}},"endTick":{{q.Item1 * 10000 + 64 * q.Item4}},"teamAEconomyType":"{{q.Item2}}","teamBEconomyType":"{{q.Item3}}","teamAEquipmentValue":{{100 * q.Item1}},"teamBEquipmentValue":1}"""))}}],
          "kills": [{ "roundNumber": 2, "victimSteamId": 76561198000000011, "tick": {{20000 + 64 * 50}} }] }
        """)!;

    [Fact]
    public void A_round_the_own_player_survives_comes_first()
    {
        Json.Map game = Game((1, "pistol", "pistol", 100), (2, "full", "full", 110), (3, "full", "full", 90), (4, "full", "eco", 115));
        DemoRound me = DemoRound.Select(game, "76561198000000011", 60, 10, 3);
        Assert.Equal((3, true, 60, 27, 30000 + 64 * 17), (me.Round, me.Own, me.Alive, me.Into, me.StartTick));
        DemoRound no = DemoRound.Select(game, "99", 60, 10, 3); Assert.Equal((2, false, "other", 47), (no.Round, no.Own, no.PlayerName, no.Into));
        Assert.Equal(76561198000000011.ToString(), game.Items("kills").Maps.First().Id("victimSteamId")); // too long for a normal number
    }

    [Fact]
    public void No_full_buy_and_a_round_that_is_too_short()
    {
        DemoRound no = DemoRound.Select(Game((1, "pistol", "pistol", 100), (4, "full", "eco", 50)), "", 60, 10, 3);
        Assert.Equal((4, false, 15, 28), (no.Round, no.FullBuy, no.Into, no.Over)); Assert.Equal(3, no.Describe(60).Count());
        Assert.Throws<InvalidDataException>(() => DemoRound.Select(Game(), "", 60, 10, 3));
    }
    /// <summary>The PowerShell version writes 2.245 as 2.25. Rounding the number itself before would make 2.24 of it.</summary>
    [Fact]
    public void A_value_in_an_advice_is_rounded_as_in_the_PowerShell_version()
    {
        var latency = new ComparedValue("Latency", "ms", 2.1, 2.245, "Worse");
        Assert.StartsWith("Latency: 2.10 to 2.25 ms", Advice.ForScores(new[] { latency }, Array.Empty<string>())[0].Problem);
    }
}
