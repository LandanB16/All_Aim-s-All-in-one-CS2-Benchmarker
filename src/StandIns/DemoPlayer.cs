using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Cs2Benchmark.StandIns;

/// <summary>
/// Our own cs2-demo. "read" writes one file or says in one line what is wrong. "play" starts the game that it is told, waits for it and puts away what CS2 writes
/// into its own folder. It writes down what it was told and which settings it was given, and changes them, as CS2 does when it closes.
/// </summary>
static class DemoPlayer
{
    static int Fail(string why) { Console.Error.WriteLine(why); return 1; }

    public static int Run(string[] args) => args[0] == "read" ? Read(Program.Value(args, "--demo"), Program.Value(args, "--output")) : args[0] == "play" ? Play(args) : args[0] == "watch" ? Watch(args) : args[0] == "rounds" ? Rounds(args) : 2;

    static int Read(string demo, string output)
    {
        if (Program.Behaves("slow reading")) Thread.Sleep(800);
        string ready = Path.ChangeExtension(demo, ".json"), text = File.Exists(ready) ? File.ReadAllText(ready) : "{\"game\":\"CS2\",\"mapName\":\"de_test\",\"tickrate\":64,\"tickCount\":0,\"type\":\"GOTV\",\"clientName\":\"\",\"players\":{\"76561198000000011\":{\"name\":\"me\",\"userId\":4}},\"rounds\":[{\"number\":3,\"freezeTimeEndTick\":30000,\"endTick\":36400,\"teamASide\":2,\"teamAEconomyType\":\"full\",\"teamBEconomyType\":\"full\"}],\"kills\":null,\"shots\":null}\n";
        if (!text.Contains("\"rounds\"")) return Fail("the demo is damaged"); // the real one never writes half a file
        File.WriteAllText(output, text); return 0;
    }

    /// <summary>Leaves the game open and does what it is told, line by line.</summary>
    static int Watch(string[] args)
    {
        string real = Path.Combine(Program.Home, "own", "cs2-demo.exe"); if (File.Exists(real)) return PassOn(real);
        File.AppendAllText(Path.Combine(Program.Home, "watched.txt"), string.Join(" ", args) + "\r\n");
        var start = new ProcessStartInfo(Program.Value(args, "--game"), "-insecure -novid -vconport " + FreePort()) { UseShellExecute = false }; Environment.SetEnvironmentVariable("USRLOCALCSGO", Program.Value(args, "--settings")); using Process game = Process.Start(start); Console.WriteLine("started"); if (Program.Behaves("player fails")) { Thread.Sleep(500); game.Kill(); game.WaitForExit(); return Fail("CS2 did not get to tick 1 of the demo: Host_Error"); }
        Thread.Sleep(700); Console.WriteLine("at " + Program.Value(args, "--start")); Console.Out.Flush();
        new Thread(() => { for (string line; (line = Console.In.ReadLine()) != null && line != "quit";) { File.AppendAllText(Path.Combine(Program.Home, "remote.txt"), line + "\n"); if (line.StartsWith("goto ")) { Thread.Sleep(200); Console.WriteLine("at " + line.Substring(5)); Console.Out.Flush(); } } try { if (!game.CloseMainWindow() || !game.WaitForExit(3000)) game.Kill(); } catch (InvalidOperationException) { } }) { IsBackground = true }.Start();
        game.WaitForExit(); Console.WriteLine("Counter-Strike closed"); return 0;
    }

    /// <summary>The real one does it. Only reading is still played, because there is no real demo in the tests.</summary>
    static int PassOn(string real)
    {
        string line = Environment.CommandLine; int program = line.StartsWith("\"") ? line.IndexOf('"', 1) + 1 : line.IndexOf(' '); File.AppendAllText(Path.Combine(Program.Home, "watched.txt"), line.Substring(program).Trim() + "\r\n");
        using Process p = Process.Start(new ProcessStartInfo(real, line.Substring(program)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true });
        new Thread(() => { for (string said; (said = Console.In.ReadLine()) != null;) { p.StandardInput.WriteLine(said); p.StandardInput.Flush(); } p.StandardInput.Close(); }) { IsBackground = true }.Start(); p.ErrorDataReceived += (_, e) => { if (e.Data != null) Console.Error.WriteLine(e.Data); }; p.BeginErrorReadLine();
        for (string said; (said = p.StandardOutput.ReadLine()) != null;) { Console.WriteLine(said); Console.Out.Flush(); } p.WaitForExit(); return p.ExitCode;
    }

    static int FreePort() { var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); l.Start(); try { return ((System.Net.IPEndPoint)l.LocalEndpoint).Port; } finally { l.Stop(); } }

    /// <summary>
    /// One game for many parts. It waits before each one until it is told to play it. The clock it says runs as in a real game, but nobody has to wait so long: the recorder looks into
    /// the file "playing.txt" for the ticks and times of the part, and writes all of its frames.
    /// </summary>
    static int Rounds(string[] args)
    {
        string settings = Path.Combine(Program.Value(args, "--settings"), "cfg"), profile = Path.Combine(Program.Home, @"steamapps\common\Counter-Strike Global Offensive\game\csgo\timedemo_profile.csv"), playing = Path.Combine(Program.Home, "playing.txt"); bool there = File.Exists(profile); double rate = double.Parse(Program.Value(args, "--rate"), CultureInfo.InvariantCulture); int part = 0;
        void Say(string line) { Console.WriteLine(line); Console.Out.Flush(); }
        File.AppendAllText(Path.Combine(Program.Home, "watched.txt"), string.Join(" ", args) + "\r\n"); File.AppendAllText(Path.Combine(Program.Home, "settings-in-use.txt"), string.Concat(Directory.GetFiles(settings).OrderBy(f => f, StringComparer.Ordinal).Select(f => $"{Path.GetFileName(f)}: {File.ReadAllText(f)}\n")));
        using Process game = Process.Start(new ProcessStartInfo(Program.Value(args, "--game"), "demo 600") { UseShellExecute = false }); Say("started"); File.WriteAllText(profile, "frames"); foreach (string f in Directory.GetFiles(settings)) File.WriteAllText(f, "saved by CS2"); Thread.Sleep(700); string[] now = new string[0]; bool quit = false;
        new Thread(() => { game.WaitForExit(); if (quit) return; Thread.Sleep(200); if (!there) File.Delete(profile); Console.Error.WriteLine("CS2 was closed before part " + part + " had ended: Host_Error"); Environment.Exit(1); }) { IsBackground = true }.Start();
        for (string line; (line = Console.In.ReadLine()) != null && line != "quit";)
        {
            File.AppendAllText(Path.Combine(Program.Home, "remote.txt"), line + "\n");
            if (line.StartsWith("part ")) { now = line.Substring(5).Split(':'); part++; if (part > 1 && Program.Behaves("jump never arrives")) { quit = true; game.Kill(); game.WaitForExit(); if (!there) File.Delete(profile); return Fail($"CS2 did not get to tick {now[0]} of the demo within 60 s: Host_Error"); } Say($"part {part} ready tick {now[0]}"); }
            else if (line == "go")
            {
                double from = double.Parse(now[0], CultureInfo.InvariantCulture), to = double.Parse(now[1], CultureInfo.InvariantCulture), clock = Program.Counter, end = clock + (to - from) / rate * 1000; Say(string.Format(CultureInfo.InvariantCulture, "part {0} tick {1} clock {2:0.0000}", part, from, clock));
                bool hidden = part == 6 && Program.Once("hides in a round"); if (hidden) { File.WriteAllText(Path.Combine(Program.Home, "hide.txt"), ""); InFront(1500); }
                Thread.Sleep(300); if (part == 2 && Program.Once("records nothing")) File.Delete(playing); else File.WriteAllText(playing, string.Format(CultureInfo.InvariantCulture, "{0} {1:R} {2:R} {3:R}", from, rate, clock, end)); Say(string.Format(CultureInfo.InvariantCulture, "part {0} end tick {1} clock {2:0.0000}", part, to, end));
            }
        }
        quit = true; try { game.Kill(); } catch (InvalidOperationException) { } game.WaitForExit(); if (!there) File.Delete(profile); Say("Counter-Strike closed"); return 0;
    }

    /// <summary>Another window takes the place of the game. The game also hides itself, because Windows does not let every program come to the front.</summary>
    static void InFront(int milliseconds)
    {
        var t = new Thread(() => { using var f = new Form { Text = "Another window", TopMost = true }; var close = new System.Windows.Forms.Timer { Interval = milliseconds }; close.Tick += delegate { f.Close(); }; f.Shown += delegate { f.Activate(); close.Start(); }; Application.Run(f); }); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
    }

    static int Play(string[] args)
    {
        string settings = Path.Combine(Program.Value(args, "--settings"), "cfg"), profile = Path.Combine(Program.Home, @"steamapps\common\Counter-Strike Global Offensive\game\csgo\timedemo_profile.csv"); bool there = File.Exists(profile);
        File.AppendAllText(Path.Combine(Program.Home, "watched.txt"), string.Join(" ", args) + "\r\n"); File.AppendAllText(Path.Combine(Program.Home, "settings-in-use.txt"), string.Concat(Directory.GetFiles(settings).OrderBy(f => f, StringComparer.Ordinal).Select(f => $"{Path.GetFileName(f)}: {File.ReadAllText(f)}\n")));
        using Process game = Process.Start(new ProcessStartInfo(Program.Value(args, "--game"), "demo " + (Program.Behaves("player fails") ? "2" : "6")) { UseShellExecute = false });
        Console.WriteLine($"The demo plays from tick {Program.Value(args, "--from")}"); File.WriteAllText(profile, "frames"); foreach (string f in Directory.GetFiles(settings)) File.WriteAllText(f, "saved by CS2");
        game.WaitForExit(); if (Program.Behaves("player hangs")) Thread.Sleep(120000); if (!there) File.Delete(profile);
        if (game.ExitCode != 0 || Program.Behaves("player fails")) return Fail("CS2 did not play the part to its end: Host_Error"); // also when somebody else has ended the game
        Console.WriteLine("Counter-Strike closed"); return 0;
    }
}
