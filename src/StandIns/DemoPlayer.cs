using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cs2Benchmark.StandIns;

/// <summary>
/// Our own cs2-demo. "read" writes one file or says in one line what is wrong. "play" starts the game that it is told, waits for it and puts away what CS2 writes
/// into its own folder. It writes down what it was told and which settings it was given, and changes them, as CS2 does when it closes.
/// </summary>
static class DemoPlayer
{
    static int Fail(string why) { Console.Error.WriteLine(why); return 1; }

    public static int Run(string[] args) => args[0] == "read" ? Read(Program.Value(args, "--demo"), Program.Value(args, "--output")) : args[0] == "play" ? Play(args) : args[0] == "watch" ? Watch(args) : 2;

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
