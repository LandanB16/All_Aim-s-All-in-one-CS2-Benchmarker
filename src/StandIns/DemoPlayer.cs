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

    public static int Run(string[] args) => args[0] == "read" ? Read(Program.Value(args, "--demo"), Program.Value(args, "--output")) : args[0] == "play" ? Play(args) : 2;

    static int Read(string demo, string output)
    {
        if (Program.Behaves("slow reading")) Thread.Sleep(800);
        string ready = Path.ChangeExtension(demo, ".json"), text = File.Exists(ready) ? File.ReadAllText(ready) : "{\"game\":\"CS2\",\"mapName\":\"de_test\",\"tickrate\":64,\"tickCount\":0,\"type\":\"GOTV\",\"clientName\":\"\",\"players\":{\"76561198000000011\":{\"name\":\"me\",\"userId\":4}},\"rounds\":[{\"number\":3,\"freezeTimeEndTick\":30000,\"endTick\":36400,\"teamASide\":2,\"teamAEconomyType\":\"full\",\"teamBEconomyType\":\"full\"}],\"kills\":null,\"shots\":null}\n";
        if (!text.Contains("\"rounds\"")) return Fail("the demo is damaged"); // the real one never writes half a file
        File.WriteAllText(output, text); return 0;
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
