using System;
using System.Collections.Generic;
using System.Linq;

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
        var parts = new List<(int From, int To)>();
        foreach ((double from, double to) in all.OrderBy(p => p.From))
        {
            int start = (int)Math.Max(1, Math.Round(from - Lead * rate)), end = (int)Math.Round(to);
            if (parts.Count > 0 && start <= parts[^1].To + rate) parts[^1] = (parts[^1].From, Math.Max(parts[^1].To, end)); else parts.Add((start, end)); // two kills in a row are one part
        }
        return parts;
    }

    public static double Seconds(IEnumerable<(int From, int To)> parts, double rate) => parts.Sum(p => p.To - p.From) / rate;

    /// <summary>What CS2 runs before each part.</summary>
    public string Console()
    {
        var lines = new List<string>(); if (ConfigFile.Length > 0) lines.Add($"exec {(ConfigFile.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ? ConfigFile.Substring(0, ConfigFile.Length - 4) : ConfigFile)}");
        lines.AddRange(Commands.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("//", StringComparison.Ordinal)));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// The file for "--config-file". What is not in it, such as the codec and the quality, comes from the video settings of CS Demo Manager. It takes everything
    /// after # and // out of the file as a comment, even inside a text, so these signs are written in another way.
    /// </summary>
    public string ToConfig()
    {
        string console = Console();
        string text = new Json.Map
        {
            ["demoPath"] = DemoFile, ["outputFolderPath"] = Folder, ["outputFileName"] = Name, ["width"] = Width, ["height"] = Height, ["framerate"] = Fps, ["closeGameAfterRecording"] = true, ["concatenateSequences"] = Parts.Count > 1,
            ["sequences"] = new Json.List(Parts.Select((p, i) => (object?)new Json.Map
            {
                ["number"] = i + 1, ["startTick"] = p.From, ["endTick"] = p.To, ["showXRay"] = XRay, ["showAssists"] = true, ["showOnlyDeathNotices"] = OnlyKillFeed, ["playersOptions"] = new Json.List(), ["cameras"] = new Json.List(),
                ["playerCameras"] = Player.Length == 0 ? new Json.List() : new Json.List { new Json.Map { ["tick"] = p.From, ["playerSteamId"] = Player, ["playerName"] = PlayerName } },
                ["playerVoicesEnabled"] = Voices, ["recordAudio"] = Sound, ["deathNoticesDuration"] = 5, ["cfg"] = console
            }))
        }.ToText();
        return text.Replace("#", "\\u0023").Replace("/", "\\/");
    }
}
