using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Cs2Benchmark.StandIns;

/// <summary>
/// The command "video" of CS Demo Manager. The names of its folders and files, what it says and how it ends are those of version 3.21.1: the film is in a folder with
/// a random name, a single part has a name of its own, and after an error half a film can be left. When CS2 itself records, its pictures are in the folder of the
/// game, and everything there is deleted before and after. A second process stays in the background, as the server of CS Demo Manager does: it cleans up when this
/// one is ended from outside.
/// </summary>
static class VideoMaker
{
    static void Say(string line, bool error = false) { using Stream s = error ? Console.OpenStandardError() : Console.OpenStandardOutput(); byte[] text = new UTF8Encoding(false).GetBytes(line + "\r\n"); s.Write(text, 0, text.Length); s.Flush(); }

    static readonly string Csgo = Path.Combine(Program.Home, @"steamapps\common\Counter-Strike Global Offensive\game\csgo"), Settings = Path.Combine(Program.Home, @"cfg\cfg"), Running = Path.Combine(Program.Home, "recording-now.txt");
    static void DeletePictures() { foreach (string f in new[] { Path.Combine(Csgo, @"csdm\movie"), Path.Combine(Csgo, "movie") }) if (Directory.Exists(f)) Directory.Delete(f, true); }

    static byte[]? shortFilm;
    static readonly string Info = Path.Combine(Csgo, "gameinfo.gi");
    static void AddPlugin()
    {
        string file = Path.Combine(Csgo, @"csdm\bin\server.dll"), text = File.ReadAllText(Info); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, "plugin");
        if (!text.Contains("Game\tcsgo/csdm")) { File.Copy(Info, Info + ".backup", true); File.WriteAllText(Info, text.Replace("Game\tcsgo", "Game\tcsgo/csdm\n\t\t\tGame\tcsgo")); }
    }
    static void RemovePlugin() { string f = Path.Combine(Csgo, "csdm"); if (Directory.Exists(f)) Directory.Delete(f, true); if (File.Exists(Info + ".backup")) { File.Copy(Info + ".backup", Info, true); File.Delete(Info + ".backup"); } }

    static int Watch(int process)
    {
        try { using Process p = Process.GetProcessById(process); p.WaitForExit(); } catch (ArgumentException) { } // it was over at once
        if (!File.Exists(Running)) return 0; string folder = File.ReadAllText(Running); foreach (Process game in Process.GetProcessesByName("cs2")) using (game) try { game.Kill(); } catch (InvalidOperationException) { }
        Thread.Sleep(700); DeletePictures(); if (Directory.Exists(folder)) foreach (string raw in Directory.GetDirectories(folder, "*-sequence")) Directory.Delete(raw, true); RemovePlugin(); File.Delete(Running); return 0;
    }

    public static int Run(string[] args)
    {
        if (args[0] == "--json") { Say("{\"isPaused\":true,\"videos\":[" + (Program.Behaves("full queue") ? "{\"id\":\"a\",\"status\":\"pending\"},{\"id\":\"b\",\"status\":\"pending\"}" : "") + "]}"); return 0; }
        if (args[0] == "watch") return Watch(int.Parse(args[1]));
        string config = File.ReadAllText(args[0]); int run = Directory.GetFiles(Program.Home, "video-*.json").Length + 1; foreach (string f in new[] { "video", $"video-{run}" }) File.WriteAllText(Path.Combine(Program.Home, f + ".json"), config);
        config = Regex.Replace(Regex.Replace(config, "(#.*)", ""), @"//.*|/\*[\s\S]*?\*/", "").Trim(); // it removes comments in this way, also inside a text
        var all = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(config); var parts = ((object[])all["sequences"]).Cast<Dictionary<string, object>>().ToList(); string end = "." + ((Dictionary<string, object>)all["ffmpegSettings"])["videoContainer"];
        string folder = Path.Combine((string)all["outputFolderPath"], Guid.NewGuid().ToString()), graphics = Path.Combine(Program.Behaves("other folder") ? Path.Combine(Program.Home, @"hlae cfg\cfg") : Settings, "cs2_video.txt"); bool pictures = (string)all["recordingSystem"] == "CS", stay = (string)all["recordingOutput"] != "video", film = (string)all["recordingOutput"] != "images";
        string Part(int i) => Path.Combine(folder, $"sequence-{parts[i]["number"]}-tick-{parts[i]["startTick"]}-to-{parts[i]["endTick"]}{end}"); string Raw(int i) => Path.Combine(folder, $"{parts[i]["number"]}-sequence");
        if (Program.Behaves("no tools")) { Say("Installing HLAE..."); Say("Installing FFmpeg..."); }
        DeletePictures(); File.WriteAllText(Running, folder); Process.Start(new ProcessStartInfo(Path.Combine(Program.Home, "csdmvideo.exe"), "watch " + Process.GetCurrentProcess().Id) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden }).Dispose(); // it must not hold the output
        AddPlugin(); Say("Waiting for the video generation..."); Say($"Recording {parts.Count} {(parts.Count == 1 ? "sequence" : "sequences")}...");
        for (int i = 0; i < parts.Count; i++) { Directory.CreateDirectory(Raw(i)); if (!pictures) File.WriteAllText(Path.Combine(Raw(i), "video" + end), "pictures"); }
        string shots = Path.Combine(Csgo, @"csdm\movie\20261227"), sound = Path.Combine(Csgo, @"movie\20261227"); if (pictures) foreach (string f in new[] { shots, sound }) { Directory.CreateDirectory(f); File.WriteAllText(Path.Combine(f, "0"), "x"); }

        if (File.Exists(graphics)) File.Copy(graphics, Path.Combine(Program.Home, "graphics-in-use.txt"), true);
        foreach (string f in new[] { graphics, Path.Combine(Program.Home, @"userdata\1\730\local\cfg\cs2_video.txt") }) { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, "other"); } // CS2 can save another resolution
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(graphics), "cs2_user_convars_0_slot0.vcfg"), "cl_drawhud 0"); // and it saves what the video has changed
        if (Program.Behaves("closed early")) shortFilm = new byte[] { 0, 0, 0, 8, (byte)'f', (byte)'t', (byte)'y', (byte)'p', 0, 0, 0, 36, (byte)'m', (byte)'o', (byte)'o', (byte)'v', 0, 0, 0, 28, (byte)'m', (byte)'v', (byte)'h', (byte)'d', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 232, 0, 0, 15, 160 }; // 4 seconds
        if (Program.Behaves("no steam")) return Fail("Failed to start the game, make sure Steam is running and you are connected.");
        if (Program.Behaves("hlae error")) // it shows an error in the window of CS2 and leaves it open, so the plugin cannot be removed
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Program.Home, "cs2.exe"), "demo 60") { UseShellExecute = true }).Dispose(); Thread.Sleep(1500); File.Delete(Running); Say("Error while generating the video\r\nHLAE returned an error.", true); return 1;
        }
        using (Process game = Process.Start(new ProcessStartInfo(Path.Combine(Program.Home, "cs2.exe"), "demo " + (Program.Behaves("stuck") ? "60" : Program.Behaves("long video") ? "8" : "3")) { UseShellExecute = false }))
        {
            for (int i = 1; !game.WaitForExit(300); i++) if (Program.Behaves("stuck")) { } else if (pictures) File.WriteAllText(Path.Combine(shots, i.ToString()), "x"); else File.AppendAllText(Path.Combine(Raw(0), "video" + end), "more");
            string cloud = Path.Combine(Program.Home, @"userdata\1\730\remote"); if (Directory.Exists(cloud)) foreach (string f in Directory.GetFiles(cloud)) File.WriteAllText(f, "volume 1"); // when it closes, perhaps in the cloud of Steam too
            if (game.ExitCode != 0 || run == 2 && Program.Behaves("second fails")) return Fail("Counter-Strike exited with an error.");
            if (Program.Behaves("closed by hand")) return Fail("Raw files not found.");
        }
        for (int i = 0; film && i < parts.Count; i++)
        {
            Say($"Converting sequence #{parts[i]["number"]} ({i + 1}/{parts.Count})..."); if (shortFilm != null) File.WriteAllBytes(Part(i), shortFilm); else File.WriteAllText(Part(i), run == 1 ? "film" : $"film {run}"); Thread.Sleep(Program.Behaves("long video") ? 700 : Program.Behaves("slow film") ? 4000 : 50);
            if (Program.Behaves("no film")) return Fail("FFmpeg returned an error.\r\nframe= 1 fps=0.0\r\nConversion failed!");
        }
        if (film && parts.Count > 1 && (bool)all["concatenateSequences"])
        {
            Say("Concatenating sequences..."); File.WriteAllText(Path.Combine(folder, all["outputFileName"] + end), "joined film"); for (int i = 0; i < parts.Count; i++) File.Delete(Part(i));
        }
        for (int i = 0; !stay && i < parts.Count; i++) Directory.Delete(Raw(i), true);
        if (Program.Behaves("folder gone")) File.WriteAllText(Path.Combine(Program.Home, "Jo\u00ebl"), "now a file"); // the video cannot be moved there
        DeletePictures(); RemovePlugin(); File.Delete(Running);
        Say($"\u001b[32m✔\u001b[39m Video generated in {folder} (4s)"); return 0;
    }

    static int Fail(string why) { DeletePictures(); RemovePlugin(); File.Delete(Running); Say("Error while generating the video\r\n" + why, true); return 1; }
}
