using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>What is known about a demo of a professional match: what is in it, where it came from, and whether a source has confirmed it.</summary>
public sealed record ProRecord
{
    /// <summary>The name of the file, without its folder.</summary>
    public string File { get; init; } = "";
    /// <summary>With the time in ticks, they say whether it is still the same demo.</summary>
    public long Size { get; init; }
    public long Changed { get; init; }

    // from the demo itself
    public string TeamA { get; init; } = "";
    public string TeamB { get; init; } = "";
    public string Map { get; init; } = "";
    public int ScoreA { get; init; }
    public int ScoreB { get; init; }

    public MatchState State { get; init; } = MatchState.NotConfirmed;
    /// <summary>Who confirmed it. Empty as long as nobody did.</summary>
    public string Source { get; init; } = "";
    /// <summary>What was compared, or why it is not confirmed.</summary>
    public string Reason { get; init; } = "";

    // where it came from
    /// <summary>The page of the match, and its title when the user saw it in the app.</summary>
    public string Page { get; init; } = "";
    public string PageTitle { get; init; } = "";
    /// <summary>The name of the downloaded file. FACEIT puts the number of the match into it.</summary>
    public string Download { get; init; } = "";
    /// <summary>The match of PandaScore for which the user downloaded it, or 0, and when that one began in UTC.</summary>
    public long MatchId { get; init; }
    public DateTime? Begin { get; init; }

    /// <summary>When it was played, in UTC, and how that is known.</summary>
    public DateTime? Played { get; init; }
    public PlayedFrom PlayedFrom { get; init; }
    public DateTime? LastCheck { get; init; }
    /// <summary>Null when it is not asked about by itself, because it is confirmed or because there is nobody to ask.</summary>
    public DateTime? NextCheck { get; init; }
    public int Tries { get; init; }
    /// <summary>"PandaScore" or "FACEIT" when only a key for it is missing. Empty otherwise.</summary>
    public string Needs { get; init; } = "";
    /// <summary>Names that the file had before. Results and settings can still have one of them.</summary>
    public IReadOnlyList<string> FormerNames { get; init; } = Array.Empty<string>();

    /// <summary>Such as "FURIA vs Natus Vincere, Mirage, 13:9". It comes from the demo and never from the name of the file, so it is empty until the demo was read.</summary>
    public string Title => new DemoFacts { TeamA = TeamA, TeamB = TeamB, Map = Map, ScoreA = ScoreA, ScoreB = ScoreB, File = File }.Title;
    public string Teams => TeamA.Length > 0 && TeamB.Length > 0 ? $"{TeamA} vs {TeamB}" : "";
    /// <summary>It is confirmed, but its name still says that it is not.</summary>
    public bool NameIsOld => State == MatchState.Confirmed && ProFiles.HasMark(File) && !ProFiles.HasMark(TeamA) && !ProFiles.HasMark(TeamB);

    static string Time(DateTime? t) => t?.ToString("o", CultureInfo.InvariantCulture) ?? "";
    static DateTime? Time(string? t) => DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime d) ? d : null;

    public Json.Map ToMap() => new()
    {
        [nameof(File)] = File, [nameof(Size)] = Size, [nameof(Changed)] = Changed.ToString(Numbers.Invariant), [nameof(TeamA)] = TeamA, [nameof(TeamB)] = TeamB, [nameof(Map)] = Map, [nameof(ScoreA)] = ScoreA, [nameof(ScoreB)] = ScoreB, [nameof(State)] = State.ToString(), [nameof(Source)] = Source, [nameof(Reason)] = Reason,
        [nameof(Page)] = Page, [nameof(PageTitle)] = PageTitle, [nameof(Download)] = Download, [nameof(MatchId)] = MatchId, [nameof(Begin)] = Time(Begin), [nameof(Played)] = Time(Played), [nameof(PlayedFrom)] = PlayedFrom.ToString(), [nameof(LastCheck)] = Time(LastCheck), [nameof(NextCheck)] = Time(NextCheck), [nameof(Tries)] = Tries, [nameof(Needs)] = Needs, [nameof(FormerNames)] = new Json.List(FormerNames)
    };

    public static ProRecord From(Json.Map m)
    {
        string Text(string key) => m.Text(key) ?? ""; long Number(string key) => (long)(m.Number(key) ?? 0); bool confirmed = Text(nameof(State)) == nameof(MatchState.Confirmed) && Text(nameof(Source)).Length > 0;
        return new()
        {
            File = Text(nameof(File)), Size = Number(nameof(Size)), Changed = long.TryParse(Text(nameof(Changed)), out long changed) ? changed : 0, TeamA = Text(nameof(TeamA)), TeamB = Text(nameof(TeamB)), Map = Text(nameof(Map)), ScoreA = (int)Number(nameof(ScoreA)), ScoreB = (int)Number(nameof(ScoreB)),
            State = confirmed ? MatchState.Confirmed : MatchState.NotConfirmed, Source = confirmed ? Text(nameof(Source)) : "", Reason = Text(nameof(Reason)), Page = Text(nameof(Page)), PageTitle = Text(nameof(PageTitle)), Download = Text(nameof(Download)), MatchId = Number(nameof(MatchId)), Begin = Time(m.Text(nameof(Begin))), Played = Time(m.Text(nameof(Played))),
            PlayedFrom = Enum.TryParse(Text(nameof(PlayedFrom)), out PlayedFrom from) && Enum.IsDefined(typeof(PlayedFrom), from) ? from : PlayedFrom.Nothing, LastCheck = Time(m.Text(nameof(LastCheck))), NextCheck = Time(m.Text(nameof(NextCheck))), Tries = (int)Number(nameof(Tries)), Needs = Text(nameof(Needs)), FormerNames = m.Items(nameof(FormerNames)).Texts.ToList()
        };
    }
}
