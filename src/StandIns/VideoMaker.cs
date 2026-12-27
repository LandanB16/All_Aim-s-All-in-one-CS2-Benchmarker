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
/// a random name, a single part has a name of its own, and after an error half a film can be left.
/// </summary>
static class VideoMaker
{
    static void Say(string line, bool error = false) { using Stream s = error ? Console.OpenStandardError() : Console.OpenStandardOutput(); byte[] text = new UTF8Encoding(false).GetBytes(line + "\r\n"); s.Write(text, 0, text.Length); s.Flush(); }

    public static int Run(string[] args)
    {
        string config = File.ReadAllText(args[0]); File.WriteAllText(Path.Combine(Program.Home, "video.json"), config);
        config = Regex.Replace(Regex.Replace(config, "(#.*)", ""), @"//.*|/\*[\s\S]*?\*/", "").Trim(); // it removes comments in this way, also inside a text
        var all = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(config); var parts = ((object[])all["sequences"]).Cast<Dictionary<string, object>>().ToList(); string end = "." + ((Dictionary<string, object>)all["ffmpegSettings"])["videoContainer"];
        string folder = Path.Combine((string)all["outputFolderPath"], Guid.NewGuid().ToString()), graphics = Path.Combine(Program.Home, @"cfg\cfg\cs2_video.txt");
        string Part(int i) => Path.Combine(folder, $"sequence-{parts[i]["number"]}-tick-{parts[i]["startTick"]}-to-{parts[i]["endTick"]}{end}"); string Raw(int i) => Path.Combine(folder, $"{parts[i]["number"]}-sequence");
        if (Program.Behaves("no tools")) { Say("Installing HLAE..."); Say("Installing FFmpeg..."); }
        Say("Waiting for the video generation..."); Say($"Recording {parts.Count} {(parts.Count == 1 ? "sequence" : "sequences")}...");
        for (int i = 0; i < parts.Count; i++) { Directory.CreateDirectory(Raw(i)); File.WriteAllText(Path.Combine(Raw(i), "video" + end), "pictures"); }

        if (File.Exists(graphics)) File.Copy(graphics, Path.Combine(Program.Home, "graphics-in-use.txt"), true);
        foreach (string f in new[] { graphics, Path.Combine(Program.Home, @"userdata\1\730\local\cfg\cs2_video.txt") }) { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, "other"); } // CS2 can save another resolution
        using (Process game = Process.Start(new ProcessStartInfo(Path.Combine(Program.Home, "cs2.exe"), "demo " + (Program.Behaves("stuck") ? "60" : Program.Behaves("long video") ? "8" : "3")) { UseShellExecute = false }))
        {
            while (!game.WaitForExit(300)) if (!Program.Behaves("stuck")) File.AppendAllText(Path.Combine(Raw(0), "video" + end), "more");
            if (game.ExitCode != 0) return Fail("Counter-Strike exited with an error.");
        }
        for (int i = 0; i < parts.Count; i++)
        {
            Say($"Converting sequence #{parts[i]["number"]} ({i + 1}/{parts.Count})..."); File.WriteAllText(Part(i), "film"); Thread.Sleep(Program.Behaves("long video") ? 700 : 50);
            if (Program.Behaves("no film")) return Fail("An error occurred while running FFmpeg.\r\nframe= 1 fps=0.0\r\nConversion failed!");
        }
        if (parts.Count > 1 && (bool)all["concatenateSequences"])
        {
            Say("Concatenating sequences..."); File.WriteAllText(Path.Combine(folder, all["outputFileName"] + end), "joined film"); for (int i = 0; i < parts.Count; i++) File.Delete(Part(i));
        }
        for (int i = 0; i < parts.Count; i++) Directory.Delete(Raw(i), true);
        Say($"\u001b[32m✔\u001b[39m Video generated in {folder} (4s)"); return 0;
    }

    static int Fail(string why) { Say("Error while generating the video\r\n" + why, true); return 1; }
}
