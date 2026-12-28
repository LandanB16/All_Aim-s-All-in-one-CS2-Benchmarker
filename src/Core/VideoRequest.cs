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
    /// <summary>The deaths of the player, each with the seconds around it.</summary>
    Deaths,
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
    /// <summary>A plain name that no other video has. CS Demo Manager and its tools only see this one.</summary>
    public string Name { get; init; } = "";
    /// <summary>The name that the user wants for the finished file, or nothing for <see cref="Name"/>.</summary>
    public string Called { get; init; } = "";
    public string Player { get; init; } = "";
    public string PlayerName { get; init; } = "";
    /// <summary>The ticks at which each part begins and ends.</summary>
    public IReadOnlyList<(int From, int To)> Parts { get; init; } = Array.Empty<(int, int)>();
    /// <summary>The ticks at which CS2 has to go back to the player. It shows somebody else after a death, and stays there in the next round.</summary>
    public IReadOnlyList<int> Views { get; init; } = Array.Empty<int>();
    /// <summary>Who is seen from which tick on, instead of the player. Empty when it is always the player.</summary>
    public IReadOnlyList<(int Tick, string Player, string Name)> Others { get; init; } = Array.Empty<(int, string, string)>();
    public int Width { get; init; } = 1920;
    public int Height { get; init; } = 1080;
    /// <summary>The size of the finished video, which is 16:9 at first.</summary>
    public (int Width, int Height) FinalSize => Options.FinalSize(Width, Height);
    public int Fps { get; init; } = 60;
    /// <summary>Why a video cannot have this size, or null.</summary>
    public static string? SizeProblem(int width, int height) => width is < 800 or > 7680 || height is < 600 or > 4320 ? "The video must have at least 800 x 600 and at most 7680 x 4320 pixels" : width % 2 + height % 2 > 0 ? "The width and the height of a video must be even numbers" : null;
    public bool OnlyKillFeed { get; init; }
    public bool XRay { get; init; }
    public bool Sound { get; init; } = true;
    public bool Voices { get; init; }
    /// <summary>A cfg file: its name in csgo/cfg, or the whole path of any other. Or nothing.</summary>
    public string ConfigFile { get; init; } = "";
    /// <summary>The commands of a cfg file that CS2 cannot run itself, because it is somewhere else. Null when it can.</summary>
    public IReadOnlyList<string>? ConfigLines { get; init; }
    /// <summary>More console commands, one in a line.</summary>
    public string Commands { get; init; } = "";
    public VideoRecorder Recorder { get; init; } = VideoRecorder.Hlae;
    /// <summary>What the user has set up in CS2, as console commands.</summary>
    public IReadOnlyList<string> OwnSettings { get; init; } = Array.Empty<string>();
    /// <summary>Everything else that can be set.</summary>
    public VideoOptions Options { get; init; } = new();
    /// <summary>How single players are shown. Empty for all in the same way.</summary>
    public IReadOnlyList<PlayerLook> Players { get; init; } = Array.Empty<PlayerLook>();
    /// <summary>The ticks at which the rounds begin, with the time before them. Only there a long recording is divided.</summary>
    public IReadOnlyList<int> RoundStarts { get; init; } = Array.Empty<int>();
    /// <summary>The settings of the video file: container, codecs and quality. Null for those of CS Demo Manager.</summary>
    public Json.Map? FileSettings { get; init; }

    /// <summary>The kills or deaths of a player, with who was on the other side. That is nobody when a player died without one.</summary>
    static List<(double Tick, string Other)> EventsOf(DemoMatch match, VideoPart part, string player, IReadOnlyCollection<int>? only) => match.Rounds.Where(r => only?.Contains(r.Number) != false).SelectMany(r =>
        part == VideoPart.Kills ? r.Kills.Select((k, i) => (k.Killer, k.Tick, Other: r.VictimOf(i))).Where(k => k.Killer == player).Select(k => (k.Tick, k.Other)) :
        r.Deaths.TryGetValue(player, out double died) ? new[] { (died, r.Kills.Select((k, i) => (k.Killer, k.Tick, Victim: r.VictimOf(i))).Where(k => k.Tick == died && k.Victim == player).Select(k => k.Killer).FirstOrDefault() ?? "") } : Array.Empty<(double, string)>()).OrderBy(e => e.Item1).ToList();

    static (double Before, double After) Around(VideoOptions options) { double before = options.Number(VideoOptions.BeforeKill), after = options.Number(VideoOptions.AfterKill); return (before, Math.Max(after, 1 - before)); } // else there would be nothing to see

    /// <summary>For <see cref="Others"/>: kills through the eyes of who dies, or deaths through those of who kills. When two are in one part, it changes halfway between them.</summary>
    public static List<(int Tick, string Player, string Name)> OthersOf(DemoMatch match, VideoPart part, string player, VideoOptions? options = null, IReadOnlyCollection<int>? only = null)
    {
        var all = new List<(int, string, string)>(); if (part is not (VideoPart.Kills or VideoPart.Deaths)) return all; double rate = match.TickRate, last = double.NegativeInfinity; (double before, double after) = Around(options ?? new());
        foreach ((double tick, string other) in EventsOf(match, part, player, only))
        {
            string who = other.Length > 0 ? other : player; bool same = tick - before * rate <= last + (after + 1) * rate; // as the parts are joined
            all.Add(((int)Math.Max(1, Math.Round(same ? (last + tick) / 2 : tick - before * rate)), who, match.NameOf(who))); last = tick;
        }
        return all;
    }

    /// <param name="round">For <see cref="VideoPart.Round"/>.</param>
    /// <param name="only">The rounds that kills, deaths and lives are taken from, or null for all.</param>
    public static List<(int From, int To)> PartsOf(DemoMatch match, VideoPart part, int round, string player, VideoOptions? options = null, IReadOnlyCollection<int>? only = null)
    {
        options ??= new(); double rate = match.TickRate, before = options.Number(VideoOptions.Lead) * rate, after = options.Number(VideoOptions.AfterRound) * rate; (double beforeKill, double afterKill) = Around(options);
        double Died(MatchRound r) => r.Deaths.TryGetValue(player, out double t) ? Math.Min(t, r.To) : r.To;
        IEnumerable<(double From, double To)> all = part switch
        {
            VideoPart.Round => match.Rounds.Where(r => r.Number == round && (player.Length == 0 || r.Has(player))).Select(r => (r.From - before, r.To + after)),
            VideoPart.Kills or VideoPart.Deaths => EventsOf(match, part, player, only).Select(e => (e.Tick - beforeKill * rate, e.Tick + afterKill * rate)),
            VideoPart.Lives => match.Rounds.Where(r => r.Has(player) && only?.Contains(r.Number) != false).Select(r => (r.From - before, Died(r) + after)),
            _ => new[] { (match.Rounds.Min(r => r.From) - before, match.Rounds.Max(r => r.To) + after) }
        };
        var parts = new List<(int From, int To)>(); int last = match.LastTick > 0 ? match.LastTick - (int)(1.25 * rate) : int.MaxValue; // CS2 is told to quit one second after the last part. It never hears it when the demo is over before, and it can jump over some ticks
        foreach ((double from, double to) in all.OrderBy(p => p.From))
        {
            int start = (int)Math.Max(1, Math.Round(from)), end = Math.Min(last, (int)Math.Round(to)); if (end <= start) continue;
            if (parts.Count > 0 && start <= parts[^1].To + rate) parts[^1] = (parts[^1].From, Math.Max(parts[^1].To, end)); else parts.Add((start, end)); // two kills in a row are one part
        }
        return parts;
    }

    /// <summary>For <see cref="Views"/>: shortly before the players can move in each round that this player is in.</summary>
    public static List<int> ViewsOf(DemoMatch match, string player) => match.Rounds.Where(r => player.Length > 0 && r.Has(player)).Select(r => (int)Math.Max(1, Math.Round(r.From - 3 * match.TickRate))).OrderBy(t => t).ToList();

    /// <summary>For <see cref="RoundStarts"/>.</summary>
    public static List<int> RoundStartsOf(DemoMatch match, VideoOptions options) => match.Rounds.Select(r => (int)Math.Max(1, Math.Round(r.From - options.Number(VideoOptions.Lead) * match.TickRate))).OrderBy(t => t).ToList();

    /// <summary>
    /// What is recorded in one start of CS2. CS2 writes every picture as a file when it records itself, so after some rounds it is closed, the video of them is made and the pictures
    /// are deleted. Then it starts again at the next round. With HLAE everything is one piece.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<(int From, int To)>> Pieces()
    {
        int rounds = (int)Options.Number(VideoOptions.RoundsPerPiece); if (Recorder != VideoRecorder.Game || rounds < 1 || RoundStarts.Count == 0 || Parts.Count == 0) return new[] { Parts };
        // a round counts when something of it is recorded
        List<int> begins = RoundStarts.Where((from, i) => Parts.Any(p => p.To > from && (i + 1 == RoundStarts.Count || p.From < RoundStarts[i + 1]))).ToList(), cuts = begins.Where((_, i) => i > 0 && i % rounds == 0).ToList();
        var pieces = new List<List<(int From, int To)>>(); int last = -1;
        foreach ((int from, int to) in Parts)
            for (int start = from; start < to;)
            {
                int piece = cuts.Count(c => c <= start), next = piece < cuts.Count ? cuts[piece] : int.MaxValue, end = to - next < 64 ? to : next; // less than a second is not worth a start of the game
                if (piece != last) { pieces.Add(new()); last = piece; } pieces[^1].Add((start, end)); start = end;
            }
        return pieces;
    }

    public static double Seconds(IEnumerable<(int From, int To)> parts, double rate) => parts.Sum(p => p.To - p.From) / rate;

    /// <summary>How much space the pictures and the sound of CS2 need before the video is made of them, for the longest piece: three bytes for each point of a picture, and stereo sound.</summary>
    public double RawBytes(double rate) => Pieces().Max(p => Seconds(p, rate)) * (3.0 * Width * Height * Fps + 200_000);
    /// <summary>About how large the video gets. It depends on what can be seen, so this is rather too much.</summary>
    public double VideoBytes(double rate) => Seconds(Parts, rate) * (0.03 * FinalSize.Width * FinalSize.Height * Fps + 40_000 + (Options[VideoOptions.Output] != "video" || Options[VideoOptions.Encoder] != "FFmpeg" ? 3.0 * Width * Height * Fps : 0));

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
        var lines = new List<string>(OwnSettings); if (ConfigLines != null) lines.AddRange(ConfigLines); else if (ConfigFile.Length > 0) lines.Add($"exec {(ConfigFile.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ? ConfigFile.Substring(0, ConfigFile.Length - 4) : ConfigFile).Replace('\\', '/')}");
        // CS Demo Manager has set these for the video before, and the own settings may have changed them again
        if (lines.Count > 0) lines.AddRange(new[] { "volume 1", "cl_hud_telemetry_frametime_show 0", "cl_hud_telemetry_ping_show 0", "cl_hud_telemetry_net_misdelivery_show 0", "cl_hud_telemetry_serverrecvmargin_graph_show 0", $"cl_draw_only_deathnotices {(OnlyKillFeed ? 1 : 0)}", $"spec_show_xray {(XRay ? 1 : 0)}" });
        lines.Add(GameSettings.NoFpsLimit); // the pictures come as fast as the PC can make them
        lines.AddRange(CommandsIn(Commands));
        return string.Join("\n", lines);
    }

    /// <summary>The commands in a text or a cfg file. What stands behind // is a comment, but not inside quotation marks.</summary>
    public static IEnumerable<string> CommandsIn(string text) => text.Split('\n').Select(l => Regex.Match(l, "^(?:\"[^\"]*\"?|(?!//)[^\"])*").Value.Trim()).Where(l => l.Length > 0);

    /// <summary>
    /// The file for "--config-file". What is not in it comes from the video settings of CS Demo Manager. It takes everything
    /// after # and // out of the file as a comment, even inside a text, so these signs are written in another way.
    /// </summary>
    /// <param name="folder">Where the video is made. CS Demo Manager writes it into a folder of its own there.</param>
    /// <param name="parts">Those of one piece, or null for all.</param>
    /// <param name="first">The number of the first part. The files are named after it.</param>
    public string ToConfig(string folder, IReadOnlyList<(int From, int To)>? parts = null, int first = 1)
    {
        parts ??= Parts; bool some = Players.Any(p => p.Changed); // when one player is named, CS Demo Manager needs all of them
        string console = Console();
        IEnumerable<(int Tick, string Player, string Name)> Seen((int From, int To) p) => Player.Length == 0 ? Array.Empty<(int, string, string)>() : Others.Count == 0 ? Views.Where(t => t > p.From && t < p.To).Prepend(p.From).Select(t => (t, Player, PlayerName)) :
            Others.Where(o => o.Tick > p.From && o.Tick < p.To).Prepend(Others.Where(o => o.Tick <= p.From).DefaultIfEmpty(Others[0]).Last() with { Tick = p.From });
        var all = new Json.Map
        {
            ["recordingSystem"] = Recorder == VideoRecorder.Hlae ? "HLAE" : "CS", ["recordingOutput"] = Options[VideoOptions.Output], ["encoderSoftware"] = Options[VideoOptions.Encoder], ["keepRawFilesOnGameError"] = Options.On(VideoOptions.KeepRaw), ["trueView"] = Options.On(VideoOptions.TrueView),
            ["demoPath"] = DemoFile, ["outputFolderPath"] = folder, ["outputFileName"] = Name, ["width"] = Width, ["height"] = Height, ["framerate"] = Fps, ["closeGameAfterRecording"] = true, ["concatenateSequences"] = parts.Count > 1 && Options.On(VideoOptions.Join),
            ["sequences"] = new Json.List(parts.Select((p, i) => (object?)new Json.Map
            {
                ["number"] = first + i, ["startTick"] = p.From, ["endTick"] = p.To, ["showXRay"] = XRay, ["showAssists"] = Options.On(VideoOptions.Assists), ["showOnlyDeathNotices"] = OnlyKillFeed, ["playersOptions"] = new Json.List(some ? Players.Select(o => (object?)new Json.Map { ["steamId"] = o.SteamId, ["playerName"] = o.Shown, ["showKill"] = o.Kills, ["highlightKill"] = o.Highlight, ["isVoiceEnabled"] = o.Voice }) : Array.Empty<object?>()), ["cameras"] = new Json.List(),
                ["playerCameras"] = new Json.List(Seen(p).Select(s => (object?)new Json.Map { ["tick"] = s.Tick, ["playerSteamId"] = s.Player, ["playerName"] = s.Name })),
                ["playerVoicesEnabled"] = Voices, ["recordAudio"] = Sound, ["deathNoticesDuration"] = Options.Number(VideoOptions.NoticeSeconds), ["cfg"] = console
            }))
        };
        if (FileSettings != null) all["ffmpegSettings"] = FileSettings;
        return all.ToText().Replace("#", "\\u0023").Replace("/", "\\/");
    }
}
