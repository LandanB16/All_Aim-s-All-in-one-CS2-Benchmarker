using System.Diagnostics;
using System.IO;
using System.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Microsoft.Win32;

namespace Cs2Benchmark.Tests.Windows;

public sealed class EngineTests : IDisposable
{
    readonly TempFolder tmp = new(); readonly List<string> said = new(); readonly Reporter report; readonly string key = @"SOFTWARE\CS2BenchTest" + Guid.NewGuid().ToString("N");
    Installation At => new() { StateFolder = tmp["state"], HwInfo = tmp["HWiNFO64.EXE"], HwInfoSettings = tmp["HWiNFO64.INI"], HwInfoKey = key, TrayKey = key + @"\Tray", DemoManagerSettings = tmp["settings.json"], SteamFolder = tmp["steam"] };
    public EngineTests() => report = new Reporter(m => said.Add(m.Text));
    public void Dispose() { Registry.CurrentUser.DeleteSubKeyTree(key, false); tmp.Dispose(); }

    // ---------- stopping ----------

    [Fact]
    public void A_stop_is_noticed_at_once_and_says_why()
    {
        string name = "test" + Guid.NewGuid().ToString("N"); using var window = new StopSignal(name); using var engine = new StopSignal(name);
        engine.Check(); engine.Wait(1); Assert.False(engine.ByInput);
        var t = Stopwatch.StartNew(); ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(100); window.Stop(true); });
        Assert.Contains("Input", Assert.Throws<StoppedException>(() => engine.Wait(20000)).Message); Assert.True(t.ElapsedMilliseconds < 5000); Assert.True(engine.ByInput);
        using var other = new StopSignal(name + "2"); other.Stop(false); Assert.Contains("You stopped", Assert.Throws<StoppedException>(other.Check).Message); Assert.False(other.ByInput);
    }

    [Fact]
    public void A_spoiled_run_is_repeated_once_and_other_errors_are_not()
    {
        using var stop = new StopSignal("t" + Guid.NewGuid().ToString("N")); int tries = 0; string old = tmp.Write("run1.csv", "half");
        T Retry<T>(Func<T> f) => (T)(object)BenchTest.WithRetry(() => { tries++; return f(); }, stop, report, 0, old)!;
        Assert.Equal("good", Retry(() => tries == 1 ? throw new SpoiledRunException("lost") : "good")); Assert.Equal((2, false), (tries, File.Exists(old))); Assert.Contains("lost. Trying once more", said[0]);
        tries = 0; Assert.Throws<SpoiledRunException>(() => Retry<int>(() => throw new SpoiledRunException("again"))); Assert.Equal(2, tries);
        tries = 0; Assert.Throws<InvalidOperationException>(() => Retry<int>(() => throw new InvalidOperationException())); Assert.Equal(1, tries);
        tries = 0; Assert.Throws<StoppedException>(() => Retry<int>(() => { stop.Stop(false); throw new SpoiledRunException("lost"); })); Assert.Equal(1, tries);
    }

    [Fact]
    public void Cleanup_goes_on_after_an_error()
    {
        bool next = false; report.Safely("testing", () => throw new IOException("on purpose")); report.Safely("testing", () => next = true);
        Assert.True(next); Assert.Equal("Problem while testing: on purpose", Assert.Single(said));
    }

    [Fact]
    public void Messages_survive_the_way_to_the_window()
    {
        foreach (var m in new[] { new EngineMessage(MessageKind.Text, "  a|b"), new EngineMessage(MessageKind.Error, "one\r\ntwo"), new EngineMessage(MessageKind.Unit, "") }) Assert.Equal(m with { Text = m.Text.Replace("\r", "") }, EngineMessage.Parse(m.ToLine()));
        Assert.Equal(new EngineMessage(MessageKind.Text, "Unhandled | x"), EngineMessage.Parse("Unhandled | x")); Assert.Equal(MessageKind.Text, EngineMessage.Parse("3|x").Kind);
    }

    // ---------- programs ----------

    [Fact]
    public void A_program_writes_into_files_and_is_not_waited_for_by_its_helpers()
    {
        using Process p = Programs.StartHidden("cmd.exe", "/c echo out& echo bad 1>&2& start /b ping -n 6 127.0.0.1 >nul& exit 7", tmp["out.txt"], tmp["err.txt"]); var t = Stopwatch.StartNew();
        Assert.True(p.WaitForExit(20000)); Assert.Equal(7, p.ExitCode); Assert.True(t.Elapsed.TotalSeconds < 4.5); Assert.Equal("out", DemoManager.ReadText(tmp["out.txt"])); Assert.Equal("bad", DemoManager.ReadText(tmp["err.txt"]));
        Assert.ThrowsAny<Exception>(() => Programs.StartHidden(tmp["none.exe"], "", tmp["out.txt"], tmp["err.txt"]));
    }

    [Fact]
    public void Programs_are_found_with_their_parent_and_command_line()
    {
        using Process p = Programs.StartHidden("cmd.exe", "/c \"ping -n 30 127.0.0.1 >nul\""); using Process self = Process.GetCurrentProcess();
        try { Assert.Equal(self.Id, Programs.Parents()[p.Id]); if (!WindowsFactAttribute.Wine) Assert.Contains("ping -n 30", Programs.CommandLine(p)); Assert.False(Programs.HasEnded(p)); }
        finally { Programs.KillChildren(p); Programs.Kill(p); }
        Assert.True(p.WaitForExit(5000)); Programs.Kill(p); Assert.True(Programs.HasEnded(p)); // ending it twice does no harm
        Assert.InRange((DateTime.Now - Programs.BootTime()).TotalDays, 0, 400);
    }

    [Fact]
    public void Input_made_by_a_program_does_not_count()
    {
        using var input = new RawInput(); int heard = 0; input.Counted += _ => heard++; Thread.Sleep(1100);
        WindowTools.BringToFront((IntPtr)1); Thread.Sleep(200); Assert.Equal((0, 0), (input.Counter.Presses, heard)); // it taps a key itself
        byte[] Message(int kind, bool device, params (int At, int Value)[] parts) { var b = new byte[48]; BitConverter.GetBytes(kind).CopyTo(b, 0); if (device) b[8] = 1; foreach (var p in parts) BitConverter.GetBytes(p.Value).CopyTo(b, 24 + p.At); return b; }
        const long Later = long.MaxValue / 4; const int Mouse = 0, Key = 1;
        Assert.False(input.Interpret(Message(Key, false, (6, 0x41)), 48, Later)); Assert.False(input.Interpret(Message(Key, true, (0, 1 << 16), (6, 0x41)), 48, Later)); // made by a program; a key that goes up
        Assert.True(input.Interpret(Message(Key, true, (6, 0x41)), 48, Later)); Assert.True(input.Interpret(Message(Mouse, true, (4, 1)), 48, Later)); // a key, a click
        Assert.False(input.Interpret(Message(Mouse, true), 48, Later)); Assert.True(input.Interpret(Message(Mouse, true, (12, -9)), 48, Later)); Assert.False(input.Interpret(Message(Mouse, true), 20, Later));
    }

    /// <summary>Windows names no device for the precision touchpad of a laptop. A tap there reaches CS2 like every other click.</summary>
    [Fact]
    public void A_touchpad_counts_although_it_has_no_device()
    {
        using var input = new RawInput(); byte[] click = new byte[48], move = new byte[48]; click[24 + 4] = 1; move[24 + 12] = 9;
        Assert.True(input.Interpret(click, 48, long.MaxValue / 4)); Assert.True(input.Interpret(move, 48, long.MaxValue / 4));
    }

    // ---------- settings of other programs ----------

    [Fact]
    public void Only_the_settings_for_the_log_are_replaced() =>
        Assert.Equal("[Settings]|SensorInterval=250|SensorLogMaxTime=0|SensorsTopmost=0|SensorsOnly=1|OpenSystemSummary=0|AutoUpdate=0|Theme=1|MySensorInterval=5|[LogfileSettings]|COMP_User=1|",
            HwInfo.ForLogging("[Settings]\r\nTheme=1\r\nSensorLogMaxTime=115\r\nSensorsTopmost=1\r\nMySensorInterval=5\r\n[LogfileSettings]\r\nCOMP_User=1\r\n").Replace("\r\n", "|"));

    object? Fan => Registry.CurrentUser.OpenSubKey(key + @"\Sensors\Fan")?.GetValue("Enabled");
    bool NewList => Registry.CurrentUser.OpenSubKey(key + @"\Sensors\New") != null;
    void Make(string below) => Registry.CurrentUser.CreateSubKey(key + below)!.Dispose();

    [Fact]
    public void HWiNFO64_settings_always_come_back()
    {
        const string Own = "[Settings]\r\nTheme=1\r\nSensorLogMaxTime=115\r\n"; tmp.Write("HWiNFO64.INI", Own); using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key + @"\Sensors\Fan")!) k.SetValue("Enabled", 0);
        var hw = new HwInfo(At, report); string Ini() => File.ReadAllText(tmp["HWiNFO64.INI"]);
        hw.UseLogSettings(); Assert.NotEqual(Own, Ini()); Assert.Null(Fan); Make(@"\Sensors\New"); // HWiNFO64 writes its own list during the test
        hw.RestoreSettings(); Assert.Equal((Own, 0, false, false), (Ini(), Fan, NewList, Directory.Exists(At.HwInfoBackup))); Assert.Null(hw.Repair());

        hw.UseLogSettings(); Make(@"\Sensors\New"); tmp.Write("HWiNFO64.INI", "newer"); // a crash, then the user changed something
        Assert.Contains("were put back", hw.Repair()); Assert.Equal((Own, 0, false, false), (Ini(), Fan, NewList, Directory.Exists(At.HwInfoBackup)));
        string kept = Assert.Single(Directory.GetDirectories(tmp["state"], "hwinfo-replaced-*")); Assert.Equal("newer", File.ReadAllText(Path.Combine(kept, "HWiNFO64.INI"))); Assert.Contains(@"Sensors\New", File.ReadAllText(Path.Combine(kept, "HWiNFO64.reg")));
    }

    [Fact]
    public void CS_Demo_Manager_settings_always_come_back()
    {
        const string Own = "{\"a\":1,\"playback\": { \"width\": 800, \"height\": 600, \"displayMode\": \"windowed\", \"x\":2 }}"; File.WriteAllText(tmp["settings.json"], Own, new System.Text.UTF8Encoding(true)); var m = new DemoManager(At); byte[] before = File.ReadAllBytes(tmp["settings.json"]);
        string changed = DemoManager.WithSize(Own, "1280", "960")!; Assert.Contains("\"width\": 1280, \"height\": 960, \"displayMode\": \"fullscreen\", \"x\":2", changed); Assert.Null(DemoManager.WithSize("{}", "1", "1")); Assert.Null(DemoManager.WithSize(Own + "}", "1", "1"));
        m.UseSettings(changed); m.RestoreSettings(); Assert.Equal(before, File.ReadAllBytes(tmp["settings.json"])); Assert.Null(m.Repair());
        m.UseSettings(changed); Assert.Contains("were put back", m.Repair()); Assert.Equal(before, File.ReadAllBytes(tmp["settings.json"])); Assert.False(File.Exists(At.DemoManagerBackup)); Assert.Single(Directory.GetDirectories(tmp.Path, "bench-replaced-*"));
        m.UseSettings(changed); File.SetLastWriteTimeUtc(tmp["settings.json"], DateTime.UtcNow.AddDays(7)); Assert.Contains("so they stay as they are", m.Repair()); Assert.Equal(changed, File.ReadAllText(tmp["settings.json"])); Assert.False(File.Exists(At.DemoManagerBackup)); Assert.Equal(before, File.ReadAllBytes(Assert.Single(Directory.GetFiles(Path.GetDirectoryName(At.DemoManagerBackup)!, Path.GetFileName(At.DemoManagerBackup) + "-*"))));
    }

    [Fact]
    public void The_last_Steam_user_is_found()
    {
        const string One = "\"76561198000000011\" { \"AccountName\" \"a\" \"MostRecent\" \"0\" }", Two = "\"76561198000000022\" { \"mostrecent\"\t\t\"1\" }";
        Assert.Equal("76561198000000022", DemoManager.LastUser(One + Two)); Assert.Equal("76561198000000011", DemoManager.LastUser(One)); Assert.Equal("", DemoManager.LastUser(One + One.Replace("11", "12"))); Assert.Equal("", DemoManager.LastUser(""));
    }

    /// <summary>What says when an account was used comes after its name in this file, and a name can have any sign in it.</summary>
    [Theory]
    [InlineData("bob")]
    [InlineData("{TAG} bob")]
    [InlineData("a}{b \\\\")]
    [InlineData("\\\"} x")]
    public void An_account_is_found_whatever_its_name_is(string name)
    {
        string text = $"\"users\"\n{{\n\"76561198000000011\"\n{{\n\"PersonaName\"\t\t\"brother\"\n\"MostRecent\"\t\t\"0\"\n\"Timestamp\"\t\t\"5\"\n}}\n\"76561198000000022\"\n{{\n\"PersonaName\"\t\t\"{name}\"\n\"MostRecent\"\t\t\"1\"\n\"Timestamp\"\t\t\"900\"\n}}\n}}\n";
        Assert.Equal("76561198000000022", DemoManager.LastUser(text)); Assert.Equal(new[] { "76561198000000022", "76561198000000011" }, DemoManager.UsersByTime(text));
    }

    /// <summary>A PC with a graphics card can have a second chip in its processor.</summary>
    /// <summary>Windows keeps the plan of the test after a crash, so the note about the own one is all there is.</summary>
    [Fact]
    public void The_own_power_plan_comes_back_after_a_crash()
    {
        var pc = new PretendPower(); Installation at = At with { Power = pc }; var plan = new PowerPlan(at); Guid other = Guid.NewGuid(); Assert.Null(plan.Repair());
        plan.Use(); Assert.Equal(PowerPlan.High, pc.Now); Assert.Equal("An earlier test was interrupted. Your power plan Balanced was put back", Assert.Single(EngineChecks.Repair(at, 1), m => m.Contains("power"))); Assert.Equal(PretendPower.Balanced, pc.Now); Assert.False(File.Exists(at.PowerState)); Assert.Null(plan.Restore());
        plan.Use(); plan.Use(); plan.Restore(); Assert.Equal(PretendPower.Balanced, pc.Now); // the second test did not take the plan of the first for the own one
        plan.Use(); pc.Now = other; Assert.Null(plan.Repair()); Assert.Equal(other, pc.Now); Assert.False(File.Exists(at.PowerState)); // the user has chosen another one since then
        pc.Now = PowerPlan.High; pc.Used.Clear(); Assert.Contains("as always", plan.Use()); Assert.Empty(pc.Used); Assert.False(File.Exists(at.PowerState));
        SafeFile.WriteNew(at.PowerState, new byte[40]); Assert.Contains("Power Options", Assert.Single(EngineChecks.Repair(at, 1), m => m.Contains("power"))); Assert.False(File.Exists(at.PowerState)); // it does not keep the next test from starting
    }

    /// <summary>Only reads. The real plans of the PC of the tests stay as they are.</summary>
    [WindowsFact(NeedsWindows = true)]
    public void The_plan_of_Windows_can_be_read() { var real = new PowerPlans(); Guid now = real.Active(); Assert.NotEqual(Guid.Empty, now); Assert.True(real.Has(now)); Assert.False(real.Has(Guid.NewGuid())); Assert.NotEqual("", real.Name(now)); }

    [Fact]
    public void The_power_settings_of_Windows_have_names()
    {
        Assert.Equal(("Balanced", "My plan, fast", null, null), (PcInfo.PlanName(@"@%SystemRoot%\system32\powrprof.dll,-15,Balanced"), PcInfo.PlanName("My plan, fast"), PcInfo.PlanName("@broken"), PcInfo.PlanName(null)));
        Assert.Equal(("best performance", "balanced", "other", null), (PcInfo.PowerMode("{DED574B5-45A0-4F42-8737-46345C09C238}"), PcInfo.PowerMode("00000000-0000-0000-0000-000000000000"), PcInfo.PowerMode("other"), PcInfo.PowerMode("")));
    }

    [Fact]
    public void The_settings_that_CS2_gets_are_saved_with_the_PC()
    {
        using var tmp = new TempFolder(); tmp.Write("cs2_video.txt", "\"setting.r_low_latency\" \"2\""); tmp.Write("cs2_machine_convars.vcfg", "\"fps_max\" \"0\"");
        Dictionary<string, string> all = PcInfo.Read(tmp.Path).Values.ToDictionary(v => v.Key, v => v.Value); Assert.Equal(("2", "0"), (all["NVIDIA Reflex"], all["fps_max"])); Assert.DoesNotContain("fps_max", PcInfo.Read(null).Values.Select(v => v.Key));
    }

    [Fact]
    public void The_driver_is_the_one_of_the_large_graphics_card()
    {
        (string, string, double) chip = ("Intel(R) UHD Graphics", "31", 1e9), card = ("NVIDIA GeForce RTX 5080", "32", 4e9), screen = ("Virtual Display", "1", 9e9);
        foreach (var cards in new[] { new[] { chip, card, screen }, new[] { screen, card, chip } }) Assert.Equal("32", BenchTest.DriverOf(cards)); Assert.Equal("31", BenchTest.DriverOf(new[] { chip })); Assert.Equal("", BenchTest.DriverOf(new[] { screen }));
    }

    // ---------- background apps ----------

    public static TheoryData<string, string, string?> Known()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows); const string Files = @"C:\Program Files";
        return new TheoryData<string, string, string?>
        {
            { "explorer", windows + @"\explorer.exe", "Windows" }, { "dwm", windows.ToUpperInvariant() + @"\System32\dwm.exe", "Windows" }, { "csrss", "", "protected" }, { "steamwebhelper", Files + @" (x86)\Steam\bin\steamwebhelper.exe", "Steam" },
            { "MSIAfterburner", Files + @" (x86)\MSI Afterburner\MSIAfterburner.exe", "GPU overclock tool" }, { "RTSSHooksLoader64", Files + @" (x86)\RivaTuner Statistics Server\RTSSHooksLoader64.exe", "GPU overclock tool" }, { "GPU Tweak III", Files + @" (x86)\ASUS\GPUTweakIII\GPU Tweak III.exe", "GPU overclock tool" },
            { "Monitor", Files + @" (x86)\ASUS\GPUTweakIII\Monitor.exe", "GPU overclock tool" }, { "faceitclient", Files + @"\FACEIT AC\faceitclient.exe", "anti-cheat" }, { "StartMenu", Files + @"\Open-Shell\StartMenu.exe", "Start menu" }, { "FanControl", @"C:\Tools\FanControl.exe", "fan control" },
            { "Discord", @"C:\Users\x\AppData\Local\Discord\Discord.exe", null }, { "OneDrive", Files + @"\Microsoft OneDrive\OneDrive.exe", null }, { "steamvr_fake", @"C:\Windows2\a.exe", null }
        };
    }

    [Theory, MemberData(nameof(Known))]
    public void What_must_stay_open_is_known(string name, string path, string? reason) => Assert.Equal(reason, AppFinder.KeepReason(name, path));

    [Fact]
    public void This_program_and_Windows_are_never_on_the_list()
    {
        List<RunningApp> apps = AppFinder.Find(); int self = Process.GetCurrentProcess().Id;
        Assert.DoesNotContain(apps, a => a.Processes.Any(p => p.Id == self)); Assert.DoesNotContain(apps, a => a.Keep == null && a.Name.ToLowerInvariant() is "explorer" or "dwm" or "csrss" or "winlogon" or "sihost");
        if (!WindowsFactAttribute.Wine) { string system = Environment.SystemDirectory; Assert.True(AppFinder.IsConsoleProgram(system + @"\cmd.exe")); Assert.False(AppFinder.IsConsoleProgram(system + @"\..\explorer.exe")); }
        Assert.False(AppFinder.IsConsoleProgram(tmp["none.exe"])); Assert.False(AppFinder.IsConsoleProgram(tmp.Write("tiny.exe", "MZ")));
    }

    [Fact]
    public void Command_lines_and_install_folders()
    {
        Assert.Equal(new[] { "--min \"c d\"", "-a", "" }, new[] { "\"C:\\a b\\x.exe\" --min \"c d\"", "C:\\x.exe -a", "\"C:\\a b\\x.exe\" " }.Select(AppFinder.Arguments));
        Assert.Equal(new[] { @"C:\Program Files\Epic Games", @"C:\Users\u\AppData\Local\Programs\Ollama", @"D:\s\steamapps\common\G", @"C:\t" }, new[] { @"C:\Program Files\Epic Games\a\b\x.exe", @"C:\Users\u\AppData\Local\Programs\Ollama\lib\y.exe", @"D:\s\steamapps\common\G\bin\g.exe", @"C:\t\z.exe" }.Select(AppFinder.InstallFolder));
    }

    [Fact]
    public void Only_missing_copies_are_started_again()
    {
        var two = new ClosedApp("", "", new[] { "a", "b" }, false); var was = new ClosedApp("", "", new[] { "a" }, true);
        Assert.Equal(new[] { "a", "b" }, BackgroundApps.Missing(two, null, false)); Assert.Equal(new[] { "a" }, BackgroundApps.Missing(two, new[] { "b" }, true)); Assert.Empty(BackgroundApps.Missing(was, new[] { "b" }, true)); Assert.Equal(new[] { "a" }, BackgroundApps.Missing(was, new[] { "x" }, false));
    }

    [Fact]
    public void Icons_are_hidden_and_come_back()
    {
        for (int i = 0; i < 3; i++) using (RegistryKey k = Registry.CurrentUser.CreateSubKey($@"{key}\Tray\{i}")!) { k.SetValue("ExecutablePath", $@"C:\a\app{i}.exe"); if (i < 2) k.SetValue("IsPromoted", i); }
        string Icons() => string.Concat(Enumerable.Range(0, 3).Select(i => { using RegistryKey k = Registry.CurrentUser.OpenSubKey($@"{key}\Tray\{i}")!; return $"[{k.GetValue("IsPromoted")}]"; })); var b = new BackgroundApps(At);
        Assert.Equal(new[] { "app1" }, b.HideIcons()); Assert.Equal("[0][0][]", Icons()); Assert.True(b.HasSomethingToBringBack);
        Assert.Equal(new[] { "The icons beside the clock are visible again" }, b.BringBack().Done); Assert.Equal("[0][1][]", Icons()); Assert.False(b.HasSomethingToBringBack); Assert.Empty(b.BringBack().Done);
    }

    [Fact]
    public void An_app_that_is_gone_is_named_once()
    {
        void Remember(DateTime boot) => tmp.Write("state/apps-to-bring-back.json", $"{{\"Boot\":\"{boot:s}\",\"Apps\":[{{\"Title\":\"Gone\",\"Path\":\"C:\\\\gone\\\\gone_app.exe\",\"Starts\":[\"\"],\"HadWindow\":false}}],\"Icons\":[],\"Windows\":[]}}"); // as PowerShell writes it
        var b = new BackgroundApps(At); Remember(Programs.BootTime()); Assert.Equal(new[] { @"Please start these yourself: Gone (C:\gone\gone_app.exe is gone)" }, b.BringBack().Problems); Assert.Empty(b.BringBack().Problems);
        Remember(new DateTime(2020, 1, 1)); (List<string> done, List<string> problems) = b.BringBack(); Assert.Empty(problems); Assert.Contains("do not run now: Gone", Assert.Single(done)); Assert.False(b.HasSomethingToBringBack); // nothing is started after a restart of the PC
        foreach (string bad in new[] { "{\"Boot\":\"2026", new string('\0', 200), "", "[]" }) { tmp.Write("state/apps-to-bring-back.json", bad); Assert.Contains("was damaged", Assert.Single(b.BringBack().Problems)); Assert.False(b.HasSomethingToBringBack); }
    }

    [WindowsFact(NeedsWindows = true)]
    public void An_app_is_closed_and_comes_back()
    {
        string app = tmp["SomeApp.exe"], name = "SomeApp"; File.Copy(StandIns.Program, app); tmp.Write("behavior.txt", ""); using Process p = StandIns.Start(app, "--window", tmp.Path);
        try
        {
            for (int i = 0; i < 50 && !WindowTools.HasAppWindow(p.Id); i++) Thread.Sleep(100);
            RunningApp found = Assert.Single(AppFinder.Find(), a => a.Path.Equals(app, StringComparison.OrdinalIgnoreCase)); Assert.Null(found.Keep); Assert.True(found.HasWindow); Assert.Equal(new[] { "--window" }, found.Starts); var b = new BackgroundApps(At);
            (List<string> closed, List<string> open) = b.Close(new[] { found }); Assert.Empty(open); Assert.Equal(new[] { found.Title }, closed); Assert.True(p.HasExited); Assert.True(b.HasSomethingToBringBack);
            (List<string> done, List<string> problems) = b.BringBack(); string said = string.Join("\n", done.Concat(problems));
            Assert.True(Programs.IsRunning(name), said); Assert.Empty(problems); Assert.Contains("Started again", said); Assert.False(b.HasSomethingToBringBack);
        }
        finally { Programs.KillAll(name); Thread.Sleep(300); }
    }

    [Fact]
    public void Minimized_windows_come_back()
    {
        string app = tmp["SomeApp.exe"]; File.Copy(StandIns.Program, app); tmp.Write("behavior.txt", ""); using Process p = StandIns.Start(app, "", tmp.Path);
        try
        {
            for (int i = 0; i < 50 && WindowTools.MainWindow(p.Id) == IntPtr.Zero; i++) Thread.Sleep(100);
            IntPtr w = WindowTools.MainWindow(p.Id); WindowTools.Minimize(w); for (int i = 0; i < 30 && !Native.IsIconic(w); i++) Thread.Sleep(100); Assert.True(Native.IsIconic(w));
            var state = new AppState(); state.Windows.Add(new HiddenWindow(p.Id, (long)w, false)); state.Save(At.AppState); Assert.Equal(new[] { "The minimized windows are back" }, new BackgroundApps(At).BringBack().Done);
            for (int i = 0; i < 30 && Native.IsIconic(w); i++) Thread.Sleep(100); Assert.False(Native.IsIconic(w));
        }
        finally { Programs.Kill(p); p.WaitForExit(3000); Thread.Sleep(200); }
    }

    // ---------- a test that was interrupted ----------

    [Fact]
    public void CS2_video_settings_come_back_after_a_crash()
    {
        string file = tmp.Write(@"steam\userdata\1\730\local\cfg\cs2_video.txt", "own"); var v = new VideoSettings(At); Assert.Null(v.Repair());
        v.Keep(); File.WriteAllText(file, "test"); Assert.True(v.Restore()); Assert.Equal("own", File.ReadAllText(file)); Assert.False(Directory.Exists(At.VideoBackup)); v.Keep(); Assert.False(v.Restore());

        File.SetAttributes(file, FileAttributes.ReadOnly); for (int i = 0; i < 3; i++) { v.Keep(); Assert.False(v.Restore()); } Assert.True(File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly)); Assert.Empty(Directory.GetFileSystemEntries(tmp["state"])); // some players do this on purpose
        v.Keep(); File.SetAttributes(file, FileAttributes.Normal); File.WriteAllText(file, "test"); File.SetAttributes(file, FileAttributes.ReadOnly); Assert.True(v.Restore()); Assert.Equal("own", File.ReadAllText(file)); Assert.True(File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly)); File.SetAttributes(file, FileAttributes.Normal);

        v.Keep(); File.WriteAllText(file, "test"); Assert.Throws<InvalidOperationException>(v.Keep); // the power went out; the next test must not take the changed file for the own one
        Assert.Contains("video settings from before it were put back", Assert.Single(EngineChecks.Repair(At, 1), m => m.Contains("video"))); Assert.Equal("own", File.ReadAllText(file)); Assert.Equal("test", File.ReadAllText(Assert.Single(Directory.GetFiles(tmp["state"], "video-replaced-*"))));
        v.Keep(); File.WriteAllText(file, "next week"); File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(7)); Assert.Contains("were changed long after it, so they stay as they are", Assert.Single(EngineChecks.Repair(At, 1), m => m.Contains("video"))); Assert.Equal("next week", File.ReadAllText(file)); // the user has played since then
        Assert.Equal("own", File.ReadAllText(Path.Combine(Assert.Single(Directory.GetDirectories(tmp["state"], "video-backup-2*")), "cs2_video.txt"))); File.WriteAllText(file, "own");
        v.Keep(); Assert.DoesNotContain(EngineChecks.Repair(At, 1), m => m.Contains("video")); Assert.False(Directory.Exists(At.VideoBackup)); // it had not changed anything yet
        foreach (string part in new[] { "cs2_video.txt", "about.json" })
        {
            v.Keep(); File.WriteAllBytes(Path.Combine(At.VideoBackup, part), new byte[40]); Assert.Contains("damaged", Assert.Single(EngineChecks.Repair(At, 1), m => m.Contains("video"))); Assert.Equal("own", File.ReadAllText(file)); Assert.False(Directory.Exists(At.VideoBackup)); // a power cut; the next test can start
            foreach (string aside in Directory.GetDirectories(tmp["state"], "video-backup-damaged-*")) Directory.Delete(aside, true);
        }
    }

    /// <summary>CS2 writes its video settings when it closes, so until then the copy is the only place where the own ones are safe.</summary>
    [Fact]
    public void The_copy_of_the_video_settings_stays_while_CS2_runs()
    {
        string file = tmp.Write(@"steam\userdata\1\730\local\cfg\cs2_video.txt", "own"), game = tmp["cs2.exe"]; Directory.CreateDirectory(At.Csgo); File.Copy(StandIns.Program, game); var v = new VideoSettings(At); v.Keep(); File.WriteAllText(file, "test");
        using (Process p = StandIns.Start(game, "demo 60", tmp.Path)) try { Assert.Contains("can still change them", Assert.Throws<InvalidOperationException>(() => v.Restore()).Message); Assert.Equal(("own", true), (File.ReadAllText(file), Directory.Exists(At.VideoBackup))); } finally { Programs.Kill(p); p.WaitForExit(3000); }
        File.WriteAllText(file, "test"); Assert.Contains("were put back", v.Repair()); Assert.Equal(("own", false), (File.ReadAllText(file), Directory.Exists(At.VideoBackup)));
    }

    /// <summary>The PC crashed during a demo and was started again at once. Nobody can be working with CS Demo Manager since before Windows started.</summary>
    [Fact]
    public void A_plugin_from_before_the_start_of_Windows_is_removed_at_once()
    {
        string info = Path.Combine(At.Csgo, "gameinfo.gi"), added = StandIns.Info.Replace("Game\tcsgo\n", "Game\tcsgo/csdm\n\t\t\tGame\tcsgo\n"); Directory.CreateDirectory(At.Csgo); File.WriteAllText(info, added); File.SetLastWriteTimeUtc(info, DateTime.UtcNow.AddMinutes(-3)); var m = new DemoManager(At);
        Assert.Null(m.RepairPlugin(DateTime.Now.AddMinutes(-4))); Assert.Equal(added, File.ReadAllText(info)); // the user has just started a playback there
        Assert.Contains("It was removed", m.RepairPlugin(DateTime.Now.AddMinutes(-1))); Assert.Equal(StandIns.Info, File.ReadAllText(info));
    }

    [Fact]
    public void The_settings_belong_to_the_account_that_is_signed_in()
    {
        string One(int user) => tmp.Write($@"steam\userdata\{user}\730\local\cfg\cs2_video.txt", "x"); string own = One(39734294), newer = One(5); File.SetLastWriteTimeUtc(own, new DateTime(2020, 1, 1));
        Assert.Equal(newer, At.VideoSettings()); tmp.Write(@"steam\config\loginusers.vdf", "\"76561198000000022\"\n{\n\"MostRecent\" \"1\"\n}"); Assert.Equal(own, At.VideoSettings());
    }

    [Theory]
    [InlineData(1, "", true)] // the Task Manager
    [InlineData(-1073741510, "", true)]
    [InlineData(1, "CS2 did not start", false)]
    [InlineData(0, "", false)]
    [InlineData(2, "", false)]
    [InlineData(3, "", false)]
    public void A_test_that_was_ended_from_outside_is_known(int code, string error, bool outside) => Assert.Equal(outside, App.Shell.TestSession.WasEndedFromOutside(code, error));

    [Fact]
    public void Nothing_is_put_back_while_a_test_runs()
    {
        tmp.Write(@"steam\userdata\1\730\local\cfg\cs2_video.txt", "own"); new VideoSettings(At).Keep(); using var ready = new ManualResetEvent(false); using var end = new ManualResetEvent(false);
        var test = new Thread(() => { using (TestMark.Take(1)) { ready.Set(); end.WaitOne(); } }); test.Start(); ready.WaitOne();
        Assert.Contains("still runs", Assert.Single(EngineChecks.Repair(At, 0.1))); Assert.True(Directory.Exists(At.VideoBackup)); end.Set(); test.Join();
        var killed = new Thread(() => TestMark.Take(1)); killed.Start(); killed.Join(); Assert.Empty(EngineChecks.Repair(At, 1)); Assert.False(Directory.Exists(At.VideoBackup)); // a test that was ended from outside leaves its mark behind
    }

    [Fact]
    public void The_test_stops_when_its_window_is_gone()
    {
        using Process window = Programs.StartHidden("cmd.exe", "/c \"ping -n 30 127.0.0.1 >nul\""); using var stop = new StopSignal("t" + Guid.NewGuid().ToString("N"), Process.GetProcessById(window.Id)); stop.Check();
        var ending = new Thread(() => { Thread.Sleep(200); Programs.KillChildren(window); Programs.Kill(window); }); ending.Start(); Assert.Throws<StoppedException>(() => stop.Wait(20000)); ending.Join(); Assert.False(stop.ByInput);
    }

    [Fact]
    public void A_short_LatencyMon_report_is_not_compared()
    {
        string prefix = tmp["details-latencymon"], file = prefix + "-report.txt"; File.WriteAllText(file, "LatencyMon has been analyzing your system for  00:00:10  (hh:mm:ss) on all processors."); var said = new List<EngineMessage>(); var r = new Reporter(said.Add);
        Assert.True(LatencyMon.CheckTime(prefix, 11, r)); Assert.Empty(said); Assert.False(LatencyMon.CheckTime(prefix, 60, r)); Assert.Equal(MessageKind.Problem, Assert.Single(said).Kind); Assert.Empty(Directory.GetFiles(tmp.Path, "*latencymon-report.txt")); Assert.True(File.Exists(prefix + "-report-too-short.txt"));
    }

    [Fact]
    public void A_short_report_of_our_own_program_is_named_by_its_name()
    {
        string prefix = tmp["latencymon"]; File.WriteAllText(prefix + "-report.txt", "CS2 Benchmark latency report\r\nCS2 Benchmark has been analyzing your system for  00:00:10  (hh:mm:ss) on all processors.", new System.Text.UTF8Encoding(true));
        Assert.True(LatencyMon.CheckTime(prefix, 11, report)); Assert.False(LatencyMon.CheckTime(prefix, 60, report)); Assert.Equal("cs2-latency only measured 10 of 60 s, so its results are not used.", Assert.Single(said));
    }

    [Fact]
    public void A_report_with_dropped_events_is_not_compared()
    {
        string prefix = tmp["latencymon"]; File.WriteAllText(prefix + "-report.txt", "CS2 Benchmark latency report\r\nCS2 Benchmark has been analyzing your system for  00:01:00  (hh:mm:ss) on all processors.\r\nWindows dropped 5000 events, so the numbers are too low.\r\n");
        Assert.False(LatencyMon.CheckTime(prefix, 60, report)); Assert.Equal("Windows dropped 5000 events while cs2-latency measured, so its results are too low and are not used.", Assert.Single(said)); Assert.Empty(Directory.GetFiles(tmp.Path, "*latencymon-report.txt")); Assert.True(File.Exists(prefix + "-report-incomplete.txt"));
    }

    /// <summary>Otherwise the same demo test would give other FPS with the other program, because the graphics are different.</summary>
    [Fact]
    public void Our_own_player_uses_the_settings_that_demo_tests_always_had()
    {
        string user = tmp[@"steam\userdata\5\730\local\cfg\cs2_video.txt"], manager = tmp[@"csdm\cfg\cfg\cs2_video.txt"]; SafeFile.WriteNew(user, new byte[] { 1 }); var at = new Installation { SteamFolder = tmp["steam"], DemoManagerSettings = tmp[@"csdm\settings.json"] };
        Assert.Equal((Path.GetDirectoryName(user), "your own graphics settings"), DemoTest.SettingsForDemos(at)); SafeFile.WriteNew(manager, new byte[] { 2 }); Assert.Equal((Path.GetDirectoryName(manager), "the graphics settings that CS Demo Manager uses"), DemoTest.SettingsForDemos(at));
    }

    /// <summary>The PC went off while our own program played a demo. Only a copy is left, so there is nothing to say about it.</summary>
    [Fact]
    public void The_settings_of_an_interrupted_playback_are_deleted()
    {
        string file = Path.Combine(At.DemoSettings, "cfg", "cs2_video.txt"); SafeFile.WriteNew(file, new byte[] { 1 }); File.SetAttributes(file, FileAttributes.ReadOnly); Assert.Empty(EngineChecks.Repair(At, 1)); Assert.Empty(Directory.GetFileSystemEntries(At.StateFolder)); Assert.Empty(EngineChecks.Repair(At, 1));
    }

    /// <summary>With the real program, which starts nothing else. When it is ended by force, Windows goes on with its trace.</summary>
    [WindowsFact(NeedsWindows = true)]
    public void A_trace_that_a_crash_left_behind_is_ended()
    {
        Installation at = At with { OwnLatency = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cs2-latency.exe"), Session = "CS2BenchTest" + Guid.NewGuid().ToString("N") }; Assert.Empty(EngineChecks.Repair(at, 1));
        using (Process p = Process.Start(new ProcessStartInfo(at.OwnLatency, $"--control --session {at.Session}Latency") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!) { Assert.Equal("ready", p.StandardOutput.ReadLine()); Programs.Kill(p); Assert.True(p.WaitForExit(5000)); }
        Assert.Contains("The trace of cs2-latency was still running and was ended", Assert.Single(EngineChecks.Repair(at, 1))); Assert.Empty(EngineChecks.Repair(at, 1)); Assert.Empty(EngineChecks.Repair(at with { OwnLatency = tmp["none.exe"] }, 1));
    }

    [Fact]
    public void Our_own_sensor_log_needs_its_program_and_the_driver()
    {
        Assert.Equal(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"bin\tools\cs2-sensors.exe"), At.OwnSensors); Installation at = At with { OwnSensors = tmp.Write("cs2-sensors.exe", ""), SensorDriver = @"SOFTWARE\Microsoft\Windows" }; Assert.Empty(OwnSensors.Problems(at)); // a key that every PC has
        Assert.Equal("Our own sensor log needs the driver PawnIO, which you get at https://pawnio.eu", Assert.Single(OwnSensors.Problems(at with { SensorDriver = key }))); Assert.Equal($"Not found: {tmp["none.exe"]}", Assert.Single(OwnSensors.Problems(at with { OwnSensors = tmp["none.exe"] })));
    }

    /// <summary>Settings shows this version, and Windows the one of the file. Release v3.0.1 still called itself 2.0.0.</summary>
    [Fact]
    public void The_program_says_a_version_above_the_last_release()
    {
        System.Reflection.Assembly app = typeof(App.Shell.TestSession).Assembly; Version own = app.GetName().Version; Assert.True(own > new Version(3, 0, 1, 0), $"{own}");
        Assert.Equal($"{own}", System.Text.RegularExpressions.Regex.Match(File.ReadAllText(app.Location), "<assemblyIdentity version=\"([\\d.]+)\" name=\"CS2Benchmark.app\"").Groups[1].Value);
    }

    [Fact]
    public void A_copy_that_was_only_half_deleted_is_not_used()
    {
        tmp.Write("HWiNFO64.INI", "own"); tmp.Write("state/hwinfo-backup.old/HWiNFO64.INI", "half"); var hw = new HwInfo(At, report); Assert.Null(hw.Repair()); hw.UseLogSettings(); hw.RestoreSettings(); Assert.Equal("own", File.ReadAllText(tmp["HWiNFO64.INI"])); Assert.Empty(Directory.GetDirectories(tmp["state"]));
    }
}
