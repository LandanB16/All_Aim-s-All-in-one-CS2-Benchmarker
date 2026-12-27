using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

public enum VideoPart
{
    /// <summary>One round: the one with the most grenades at once, or the one that was chosen.</summary>
    Round,
    /// <summary>The kills of the player, each with the seconds around it.</summary>
    Kills,
    /// <summary>Every round, until the player dies.</summary>
    Lives,
    /// <summary>From the first round to the last one.</summary>
    Match
}

/// <summary>Who turns what CS2 draws into a video.</summary>
public enum VideoRecorder
{
    /// <summary>The tool HLAE gives the pictures to FFmpeg at once, so nothing but the video is written.</summary>
    Hlae,
    /// <summary>CS2 itself writes every picture as a file first. That needs very much space for a while, but no other tool in the game.</summary>
    Game
}

/// <summary>A video of a demo, as CS Demo Manager's command "video" wants it.</summary>
public sealed record VideoRequest
{
    public string Root { get; init; } = "";
    public string DemoFile { get; init; } = "";
    public string Folder { get; init; } = "";
    public string Name { get; init; } = "";
    public string Player { get; init; } = "";
    public string PlayerName { get; init; } = "";
    /// <summary>The ticks at which each part begins and ends.</summary>
    public IReadOnlyList<(int From, int To)> Parts { get; init; } = Array.Empty<(int, int)>();
    /// <summary>The ticks at which CS2 has to go back to the player. It shows somebody else after a death, and stays there in the next round.</summary>
    public IReadOnlyList<int> Views { get; init; } = Array.Empty<int>();
    public int Width { get; init; } = 1920;
    public int Height { get; init; } = 1080;
    public int Fps { get; init; } = 60;
    public bool OnlyKillFeed { get; init; }
    public bool XRay { get; init; }
    public bool Sound { get; init; } = true;
    public bool Voices { get; init; }
    /// <summary>The name of a file in csgo/cfg, or nothing.</summary>
    public string ConfigFile { get; init; } = "";
    /// <summary>More console commands, one in a line.</summary>
    public string Commands { get; init; } = "";
    public VideoRecorder Recorder { get; init; } = VideoRecorder.Hlae;
    /// <summary>What the user has set up in CS2, as console commands.</summary>
    public IReadOnlyList<string> OwnSettings { get; init; } = Array.Empty<string>();
    /// <summary>The settings of the video file: container, codecs and quality. Null for those of CS Demo Manager.</summary>
    public Json.Map? FileSettings { get; init; }

    const int Lead = 3; // seconds before and after a part

    /// <param name="round">For <see cref="VideoPart.Round"/>.</param>
    public static List<(int From, int To)> PartsOf(DemoMatch match, VideoPart part, int round, string player)
    {
        double rate = match.TickRate; const int BeforeKill = 5, AfterKill = 3;
        double Died(MatchRound r) => r.Deaths.TryGetValue(player, out double t) ? Math.Min(t, r.To) : r.To;
        IEnumerable<(double From, double To)> all = part switch
        {
            VideoPart.Round => match.Rounds.Where(r => r.Number == round && (player.Length == 0 || r.Has(player))).Select(r => (r.From, r.To + Lead * rate)),
            VideoPart.Kills => match.Rounds.SelectMany(r => r.Kills.Where(k => k.Killer == player).Select(k => (k.Tick - (BeforeKill - Lead) * rate, k.Tick + AfterKill * rate))),
            VideoPart.Lives => match.Rounds.Where(r => r.Has(player)).Select(r => (r.From, Died(r) + Lead * rate)),
            _ => new[] { (match.Rounds.Min(r => r.From), match.Rounds.Max(r => r.To) + Lead * rate) }
        };
        var parts = new List<(int From, int To)>(); int last = match.LastTick > 0 ? match.LastTick - (int)(1.25 * rate) : int.MaxValue; // CS2 is told to quit one second after the last part. It never hears it when the demo is over before, and it can jump over some ticks
        foreach ((double from, double to) in all.OrderBy(p => p.From))
        {
            int start = (int)Math.Max(1, Math.Round(from - Lead * rate)), end = Math.Min(last, (int)Math.Round(to)); if (end <= start) continue;
            if (parts.Count > 0 && start <= parts[^1].To + rate) parts[^1] = (parts[^1].From, Math.Max(parts[^1].To, end)); else parts.Add((start, end)); // two kills in a row are one part
        }
        return parts;
    }

    /// <summary>For <see cref="Views"/>: shortly before the players can move in each round that this player is in.</summary>
    public static List<int> ViewsOf(DemoMatch match, string player) => match.Rounds.Where(r => player.Length > 0 && r.Has(player)).Select(r => (int)Math.Max(1, Math.Round(r.From - Lead * match.TickRate))).OrderBy(t => t).ToList();

    public static double Seconds(IEnumerable<(int From, int To)> parts, double rate) => parts.Sum(p => p.To - p.From) / rate;

    /// <summary>How much space the pictures and the sound of CS2 need before the video is made of them: three bytes for each point of a picture, and stereo sound.</summary>
    public double RawBytes(double rate) => Seconds(Parts, rate) * (3.0 * Width * Height * Fps + 200_000);
    /// <summary>About how large the video gets. It depends on what can be seen, so this is rather too much.</summary>
    public double VideoBytes(double rate) => Seconds(Parts, rate) * (0.03 * Width * Height * Fps + 40_000);

    /// <summary>
    /// The settings for the video file. They are those of CS Demo Manager, except for its old standard AVI with MP3 sound: many programs and sites only take MP4.
    /// </summary>
    /// <param name="manager">The settings file of CS Demo Manager.</param>
    public static Json.Map FileSettingsOf(Json.Map? manager)
    {
        var all = new Json.Map { ["audioBitrate"] = 256, ["constantRateFactor"] = 23, ["customLocationEnabled"] = false, ["customExecutableLocation"] = "", ["videoContainer"] = "avi", ["videoCodec"] = "libx264", ["audioCodec"] = "libmp3lame", ["inputParameters"] = "", ["outputParameters"] = "" };
        if (manager?.Child("video")?.Child("ffmpegSettings") is Json.Map own) foreach (string key in own.Keys) if (own[key] != null) all[key] = own[key];
        if (all.Text("videoContainer") == "avi" && Regex.IsMatch(all.Text("videoCodec") ?? "", "264|265|hevc|av1")) /* others do not fit into it */ { all["videoContainer"] = "mp4"; if (all.Text("audioCodec") == "libmp3lame") all["audioCodec"] = "aac"; }
        return all;
    }

    /// <summary>What CS2 runs before each part. Later lines count more.</summary>
    public string Console()
    {
        var lines = new List<string>(OwnSettings); if (ConfigFile.Length > 0) lines.Add($"exec {(ConfigFile.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ? ConfigFile.Substring(0, ConfigFile.Length - 4) : ConfigFile)}");
        // CS Demo Manager has set these for the video before, and the own settings may have changed them again
        if (lines.Count > 0) lines.AddRange(new[] { "volume 1", "cl_hud_telemetry_frametime_show 0", "cl_hud_telemetry_ping_show 0", "cl_hud_telemetry_net_misdelivery_show 0", "cl_hud_telemetry_serverrecvmargin_graph_show 0", $"cl_draw_only_deathnotices {(OnlyKillFeed ? 1 : 0)}", $"spec_show_xray {(XRay ? 1 : 0)}" });
        lines.Add(GameSettings.NoFpsLimit); // the pictures come as fast as the PC can make them
        lines.AddRange(Commands.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("//", StringComparison.Ordinal)));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// The file for "--config-file". What is not in it comes from the video settings of CS Demo Manager. It takes everything
    /// after # and // out of the file as a comment, even inside a text, so these signs are written in another way.
    /// </summary>
    /// <param name="folder">Where the video is made. CS Demo Manager writes it into a folder of its own there.</param>
    public string ToConfig(string folder)
    {
        string console = Console();
        var all = new Json.Map
        {
            ["recordingSystem"] = Recorder == VideoRecorder.Hlae ? "HLAE" : "CS", ["recordingOutput"] = "video", ["encoderSoftware"] = "FFmpeg", ["keepRawFilesOnGameError"] = false,
            ["demoPath"] = DemoFile, ["outputFolderPath"] = folder, ["outputFileName"] = Name, ["width"] = Width, ["height"] = Height, ["framerate"] = Fps, ["closeGameAfterRecording"] = true, ["concatenateSequences"] = Parts.Count > 1,
            ["sequences"] = new Json.List(Parts.Select((p, i) => (object?)new Json.Map
            {
                ["number"] = i + 1, ["startTick"] = p.From, ["endTick"] = p.To, ["showXRay"] = XRay, ["showAssists"] = true, ["showOnlyDeathNotices"] = OnlyKillFeed, ["playersOptions"] = new Json.List(), ["cameras"] = new Json.List(),
                ["playerCameras"] = new Json.List((Player.Length == 0 ? Array.Empty<int>() : Views.Where(t => t > p.From && t < p.To).Prepend(p.From)).Select(t => (object?)new Json.Map { ["tick"] = t, ["playerSteamId"] = Player, ["playerName"] = PlayerName })),
                ["playerVoicesEnabled"] = Voices, ["recordAudio"] = Sound, ["deathNoticesDuration"] = 5, ["cfg"] = console
            }))
        };
        if (FileSettings != null) all["ffmpegSettings"] = FileSettings;
        return all.ToText().Replace("#", "\\u0023").Replace("/", "\\/");
    }
}
