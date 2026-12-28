using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

/// <summary>
/// What a player has set up in CS2 and sees in a video: crosshair, viewmodel, HUD, radar and volumes. CS Demo Manager starts CS2 with an empty settings folder, so
/// these have to be given to it as console commands.
/// </summary>
public static class GameSettings
{
    /// <summary>What everything runs in CS2 with: no limit of the FPS. Valve's own text only names 0 for that, so <see cref="FpsLimitIn"/> tells what CS2 made of it.</summary>
    public const string NoFpsLimit = "fps_max -1";
    /// <summary>The value of <see cref="NoFpsLimit"/>, for the results.</summary>
    public static readonly string NoFpsLimitValue = NoFpsLimit.Substring(NoFpsLimit.IndexOf(' ') + 1);

    /// <summary>The limit that CS2 answers when it is asked for it, or null. The last answer counts.</summary>
    public static string? FpsLimitIn(IEnumerable<string> log) => log.Select(l => Regex.Match(l, @"(?<!\w)""?fps_max""?\s*=\s*""?(-?\d+)")).LastOrDefault(m => m.Success)?.Groups[1].Value;

    static readonly Regex Line = new("""^\s*"([A-Za-z_]\w*)(?:\$\d+)?"\s+"([^"\r\n]*)"\s*$""", RegexOptions.Multiline);
    // the telemetry is left out, because CS Demo Manager hides it for videos
    static readonly Regex Seen = new(@"^(cl_crosshair\w*|crosshair_\w+|cl_fixedcrosshairgap|cl_grenadecrosshair\w*|cl_ironsight_\w+|cl_observed_bot_crosshair|cl_show_observer_crosshair|cl_sniper_show_inaccuracy|viewmodel_\w+|cl_prefer_lefthanded|cl_silencer_mode|" +
        @"hud_\w+|cl_hud_(?!telemetry_)\w+|cl_radar_\w+|cl_teamcounter_\w+|cl_teamid_\w+|cl_teammate_colors_show|cl_showloadout|cl_show_team_equipment|cl_force_spec_hud_color_to_team|cl_weapon_selection_rarity_color|r_drawtracers_firstperson|safezone[xy]|snd_voipvolume|snd_(?!menu)\w+_volume)\z", RegexOptions.IgnoreCase);

    /// <summary>The console commands for what is in the files. CS2 writes such as "cl_crosshairsize$0" "2.5"; a later file counts more.</summary>
    public static List<string> Commands(IEnumerable<string> files)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string text in files) foreach (Match m in Line.Matches(text)) if (Seen.IsMatch(m.Groups[1].Value) && Regex.IsMatch(m.Groups[2].Value, @"^[\w.\- ]{1,60}\z")) found[m.Groups[1].Value] = m.Groups[2].Value.Trim();
        return found.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => $"{p.Key} {(p.Value.IndexOf(' ') < 0 ? p.Value : $"\"{p.Value}\"")}").ToList();
    }

    /// <summary>
    /// The graphics settings of the user for a window of another size. Everything else stays, so the video looks as the game does.
    /// </summary>
    public static string ForWindow(string video, int width, int height)
    {
        foreach ((string name, int value) in new[] { ("fullscreen", 0), ("coop_fullscreen", 0), ("nowindowborder", 0), ("defaultres", width), ("defaultresheight", height) }) video = Regex.Replace(video, $"(\"setting\\.{name}\"\\s+)\"[^\"]*\"", $"$1\"{value}\"");
        return video;
    }

    /// <summary>The size at which the rounds of a demo are measured. It is small, so that the graphics card is not what CS2 waits for.</summary>
    public const int RoundWidth = 1280, RoundHeight = 720;

    /// <summary>
    /// What is different in the copy of the settings while the CPU time of the rounds is measured. The recorder counts everything between two pictures as work of the CPU, so
    /// nothing may wait there: V-Sync and NVIDIA Reflex are off (their names and values: steamcommunity.com, "CS2 Options Menu"), and the limit of the FPS is taken away in the console. The others
    /// are work for the graphics card, and there is no measurement of Valve for that: edges, filtering of textures, shading, ambient occlusion, HDR and FSR. Shadows, particles, and
    /// the detail of models and textures stay as the user has them, because they also cost the CPU.
    /// </summary>
    static readonly (string Name, int Value)[] OnlyCpu =
    {
        ("mat_vsync", 0), ("r_low_latency", 0), ("fullscreen", 1), ("coop_fullscreen", 0), ("nowindowborder", 0), ("defaultres", RoundWidth), ("defaultresheight", RoundHeight),
        ("msaa_samples", 0), ("r_csgo_cmaa_enable", 0), ("r_texturefilteringquality", 0), ("shaderquality", 0), ("videocfg_ao_detail", 0), ("videocfg_hdr_detail", 3), ("videocfg_fsr_detail", 0)
    };

    /// <summary>The settings of the user for measuring the CPU. A line that is missing is added, because CS2 would choose a value of its own for it.</summary>
    public static string ForRounds(string video)
    {
        foreach ((string name, int value) in OnlyCpu)
        {
            var line = new Regex($"(\"setting\\.{name}\"\\s+)\"[^\"]*\"", RegexOptions.IgnoreCase); if (line.IsMatch(video)) { video = line.Replace(video, $"$1\"{value}\""); continue; }
            int end = video.LastIndexOf('}'); string added = $"\t\"setting.{name}\"\t\t\"{value}\"\n"; video = end < 0 ? $"{video.TrimEnd()}\n{added}" : video.Insert(end, added);
        }
        return video;
    }
}
