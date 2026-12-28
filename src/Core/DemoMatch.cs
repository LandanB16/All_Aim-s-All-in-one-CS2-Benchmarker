using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cs2Benchmark.Core;

public enum Grenade { Smoke, Fire, He, Flash, Decoy }

/// <summary>How long a grenade can be seen, in ticks.</summary>
public readonly record struct Effect(Grenade Kind, double From, double To);

/// <summary>A round of a demo. The names of the buys are those of the analyzer: pistol, eco, semi, force-buy and full.</summary>
public sealed record MatchRound
{
    public int Number { get; init; }
    /// <summary>The ticks at which the players can move, and at which the round is decided.</summary>
    public double From { get; init; }
    public double To { get; init; }
    public int BuyT { get; init; }
    public int BuyCt { get; init; }
    public string EconomyT { get; init; } = "";
    public string EconomyCt { get; init; } = "";
    public IReadOnlyList<Effect> Effects { get; init; } = Array.Empty<Effect>();
    /// <summary>The tick at which each player died.</summary>
    public IReadOnlyDictionary<string, double> Deaths { get; init; } = new Dictionary<string, double>();
    /// <summary>Who killed whom, and when.</summary>
    public IReadOnlyList<(string Killer, double Tick)> Kills { get; init; } = Array.Empty<(string, double)>();
    /// <summary>How many shots were fired in each second, from when the players can move. Empty when that is not known.</summary>
    public IReadOnlyList<int> Shots { get; init; } = Array.Empty<int>();
    /// <summary>Who died in each of <see cref="Kills"/>. A demo that was read by an older version has none.</summary>
    public IReadOnlyList<string> Victims { get; init; } = Array.Empty<string>();
    /// <summary>Who died in the kill at this place.</summary>
    public string VictimOf(int kill) => Victims.Count == Kills.Count ? Victims[kill] : Deaths.Where(d => d.Value == Kills[kill].Tick).Select(d => d.Key).FirstOrDefault() ?? "";
    /// <summary>Who was in this round. Empty when that is not known.</summary>
    public IReadOnlyCollection<string> Present { get; init; } = Array.Empty<string>();
    /// <summary>Whether a player was in this round. Somebody who has left never dies any more, and must not count as one who lives long.</summary>
    public bool Has(string player) => Present.Count == 0 || Present.Contains(player);
}

/// <summary>What the app needs to know about a demo. It is small enough to be kept, so each demo is only read once.</summary>
public sealed record DemoMatch
{
    // measured in real matches. The incendiary of the CTs burns for less time since the update of 23 May 2024
    const double SmokeSeconds = 22, MolotovSeconds = 7, IncendiarySeconds = 5.5, SmokeReach = 150;
    // how long the explosions themselves can be seen
    const double HeSeconds = 1.5, FlashSeconds = 1, DecoySeconds = 15;

    public string Map { get; init; } = "";
    public double TickRate { get; init; } = 64;
    /// <summary>The last tick of the demo, or 0 when it is not known.</summary>
    public int LastTick { get; init; }
    /// <summary>Who recorded it, if it was a player and not the server.</summary>
    public string Recorder { get; init; } = "";
    /// <summary>The names that the server gave the teams. Empty when it gave none, and TeamsKnown says whether that was looked at: earlier versions of the app did not.</summary>
    public string TeamA { get; init; } = "";
    public string TeamB { get; init; } = "";
    /// <summary>The rounds that each team won in this demo.</summary>
    public int ScoreA { get; init; }
    public int ScoreB { get; init; }
    public bool TeamsKnown { get; init; }
    public IReadOnlyDictionary<string, string> Players { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<MatchRound> Rounds { get; init; } = Array.Empty<MatchRound>();

    /// <summary>"de_dust2" as people say it: "Dust2".</summary>
    public static string MapName(string map)
    {
        string name = map.Substring(map.IndexOf('_') + 1).Replace('_', ' '); return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : map;
    }

    /// <summary>Whether somebody is in any round. CS Demo Manager also lists who only watched or left before the first one.</summary>
    public bool Plays(string player) => Players.ContainsKey(player) && Rounds.Any(r => r.Has(player));
    public string NameOf(string player) => Players.TryGetValue(player, out string? name) ? name : "";

    /// <summary>Reads the result of CS Demo Manager's analyzer, or of our own program, which gives everything the same name.</summary>
    public static DemoMatch From(Json.Map data)
    {
        if (data.Text("game") is { Length: > 0 } game && !game.StartsWith("CS2", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("This is a demo of CS:GO, which CS2 cannot play");
        double rate = data.Number("tickrate") is double r && r > 0 ? r : 64;
        Json.Map names = data.Child("players") ?? new Json.Map();
        ILookup<int, Json.Map> At(string list) => data.Items(list).Maps.ToLookup(x => (int)(x.Number("roundNumber") ?? 0));
        ILookup<int, Json.Map> smokes = At("smokesStart"), gone = At("grenadeProjectilesDestroy"), he = At("heGrenadesExplode"), flashes = At("flashbangsExplode"), decoys = At("decoysStart"), kills = At("kills"), economies = At("playerEconomies"), shots = At("shots");
        // who takes part in a round leaves some trace in it. These lists are only used for that
        (string List, string[] Who)[] traces = { ("shots", new[] { "playerSteamId" }), ("damages", new[] { "attackerSteamId", "victimSteamId" }), ("playersBuy", new[] { "playerSteamId" }), ("playersFlashed", new[] { "flashedSteamId", "flasherSteamId" }), ("grenadeProjectilesDestroy", new[] { "throwerSteamId" }), ("kills", new[] { "killerSteamId", "victimSteamId", "assisterSteamId" }) };
        bool traced = data.Items("shots").Maps.Any() && data.Items("damages").Maps.Any(); var active = traces.SelectMany(t => data.Items(t.List).Maps.SelectMany(x => t.Who.Select(w => ((int)(x.Number("roundNumber") ?? 0), x.Id(w))))).ToLookup(x => x.Item1, x => x.Item2);

        var rounds = new List<MatchRound>();
        foreach (Json.Map round in data.Items("rounds").Maps.Where(x => x.Number("endTick") > x.Number("freezeTimeEndTick")))
        {
            int n = (int)(round.Number("number") ?? 0); bool aIsT = round.Number("teamASide") != 3; // 2 is T, 3 is CT
            var deaths = new Dictionary<string, double>(); var killed = new List<(string, double)>(); var victims = new List<string>();
            foreach (Json.Map k in kills[n])
                if (k.Number("tick") is double tick)
                {
                    string victim = k.Id("victimSteamId"), killer = k.Id("killerSteamId"); deaths[victim] = deaths.TryGetValue(victim, out double before) ? Math.Min(before, tick) : tick; // who takes over a bot can die twice
                    if (killer.Length > 0 && killer != "0" && killer != victim) { killed.Add((killer, tick)); victims.Add(victim); }
                }
            // the list of buys is not always complete, but who kills or dies was there too
            var present = new HashSet<string>(economies[n].Select(e => e.Id("steamId")));
            // who has left during the time to buy is still in the list of this round, but does nothing in it and is not in the next one
            if (traced && economies[n + 1].Any()) present.ExceptWith(present.Where(id => !active[n].Contains(id) && economies[n + 1].All(e => e.Id("steamId") != id)).ToList());
            if (present.Count > 0) { present.UnionWith(deaths.Keys); present.UnionWith(killed.Select(k => k.Item1)); }
            int Buy(string team) => (int)(round.Number($"{team}EquipmentValue") ?? 0); string Kind(string team) => round.Text($"{team}EconomyType") ?? "";
            rounds.Add(new MatchRound
            {
                Number = n, From = round.Number("freezeTimeEndTick")!.Value, To = round.Number("endTick")!.Value, Deaths = deaths, Kills = killed, Victims = victims, Present = present,
                BuyT = Buy(aIsT ? "teamA" : "teamB"), BuyCt = Buy(aIsT ? "teamB" : "teamA"), EconomyT = Kind(aIsT ? "teamA" : "teamB"), EconomyCt = Kind(aIsT ? "teamB" : "teamA"),
                Effects = Effects(rate, smokes[n], gone[n], he[n], flashes[n], decoys[n]), Shots = Shots(round, shots[n], rate)
            });
        }
        if (rounds.Count == 0) throw new InvalidDataException("The demo has no complete round");
        // "Team A" and "Team B" are the names that the analyzer gives teams without one
        string Team(string team, string none) => data.Child(team)?.Text("name")?.Trim() is { Length: > 0 } name && name != none ? name : ""; int Won(string team) => (int)(data.Child(team)?.Number("score") ?? 0);
        return new DemoMatch
        {
            Map = data.Text("mapName") ?? "", TickRate = rate, LastTick = (int)(data.Number("tickCount") ?? 0), Recorder = data.Text("type") == "POV" ? data.Text("clientName") ?? "" : "",
            TeamA = Team("teamA", "Team A"), TeamB = Team("teamB", "Team B"), ScoreA = Won("teamA"), ScoreB = Won("teamB"), TeamsKnown = true,
            Players = names.Keys.ToDictionary(id => id, id => names.Child(id)?.Text("name") ?? id), Rounds = rounds
        };
    }

    /// <summary>Our own program has counted them. CS Demo Manager lists each shot with its tick.</summary>
    static int[] Shots(Json.Map round, IEnumerable<Json.Map> shots, double rate)
    {
        if (round.Has("shotsPerSecond")) return round.Items("shotsPerSecond").Select(n => n is double d ? (int)d : 0).ToArray();
        double from = round.Number("freezeTimeEndTick")!.Value, to = round.Number("endTick")!.Value; double[] ticks = shots.Select(s => s.Number("tick")).Where(t => t >= from && t < to).Select(t => t!.Value).ToArray(); if (ticks.Length == 0) return Array.Empty<int>();
        var count = new int[(int)Math.Ceiling((to - from) / rate)]; foreach (double t in ticks) count[Math.Min(count.Length - 1, (int)((t - from) / rate))]++; return count;
    }

    static List<Effect> Effects(double rate, IEnumerable<Json.Map> smokes, IEnumerable<Json.Map> gone, IEnumerable<Json.Map> he, IEnumerable<Json.Map> flashes, IEnumerable<Json.Map> decoys)
    {
        // some events are listed twice. A number of 0 says that the grenade is not known
        static bool Known(Json.Map x) => x.Id("projectileId") is not ("" or "0");
        static List<Json.Map> Once(IEnumerable<Json.Map> all) => all.Where(x => x.Number("tick") != null).GroupBy(x => x.Id("projectileId")).SelectMany(g => Known(g.First()) ? g.Take(1) : g).ToList();
        static double Tick(Json.Map x) => x.Number("tick")!.Value;
        static double Apart(Json.Map a, Json.Map b) => Math.Sqrt(Math.Pow((a.Number("x") ?? 0) - (b.Number("x") ?? 0), 2) + Math.Pow((a.Number("y") ?? 0) - (b.Number("y") ?? 0), 2) + Math.Pow((a.Number("z") ?? 0) - (b.Number("z") ?? 0), 2)); // a smoke on another floor puts nothing out

        List<Json.Map> destroyed = Once(gone); var ends = destroyed.Where(Known).ToDictionary(x => x.Id("projectileId"), Tick);
        var clouds = Once(smokes).Select(s => (At: s, From: Tick(s), To: ends.TryGetValue(s.Id("projectileId"), out double end) && end > Tick(s) ? end : Tick(s) + SmokeSeconds * rate)).ToList();
        var all = clouds.Select(c => new Effect(Grenade.Smoke, c.From, c.To)).ToList();
        foreach (Json.Map fire in destroyed.Where(x => x.Text("grenadeName") is "Molotov" or "Incendiary Grenade"))
        {
            double from = Tick(fire), to = from + (fire.Text("grenadeName") == "Molotov" ? MolotovSeconds : IncendiarySeconds) * rate; var near = clouds.Where(c => Apart(c.At, fire) < SmokeReach).ToList();
            if (near.Any(c => c.From <= from && c.To > from)) continue; // it fell into a smoke and never burned
            foreach (var c in near) if (c.From > from) to = Math.Min(to, c.From);
            all.Add(new Effect(Grenade.Fire, from, to));
        }
        void Add(IEnumerable<Json.Map> events, Grenade kind, double seconds) => all.AddRange(Once(events).Select(x => new Effect(kind, Tick(x), Tick(x) + seconds * rate)));
        Add(he, Grenade.He, HeSeconds); Add(flashes, Grenade.Flash, FlashSeconds); Add(decoys, Grenade.Decoy, DecoySeconds);
        return all.OrderBy(e => e.From).ToList();
    }

    // ---------- the short form that is kept ----------

    public Json.Map ToJson()
    {
        static Json.Map Texts(IEnumerable<KeyValuePair<string, string>> all) { var m = new Json.Map(); foreach (var p in all) m[p.Key] = p.Value; return m; }
        static Json.Map Numbers(IEnumerable<KeyValuePair<string, double>> all) { var m = new Json.Map(); foreach (var p in all) m[p.Key] = p.Value; return m; }
        var all = new Json.Map
        {
            ["Map"] = Map, ["TickRate"] = TickRate, ["LastTick"] = LastTick, ["Recorder"] = Recorder, ["Players"] = Texts(Players),
            ["Rounds"] = new Json.List(Rounds.Select(r => (object?)new Json.Map
            {
                ["Number"] = r.Number, ["From"] = r.From, ["To"] = r.To, ["BuyT"] = r.BuyT, ["BuyCt"] = r.BuyCt, ["EconomyT"] = r.EconomyT, ["EconomyCt"] = r.EconomyCt, ["Deaths"] = Numbers(r.Deaths), ["Present"] = new Json.List(r.Present), ["Shots"] = new Json.List(r.Shots.Select(n => (object?)n)),
                ["Effects"] = new Json.List(r.Effects.SelectMany(e => new object?[] { e.Kind.ToString(), e.From, e.To })), ["Kills"] = new Json.List(r.Kills.SelectMany(k => new object?[] { k.Killer, k.Tick })), ["Victims"] = new Json.List(r.Victims)
            }))
        };
        if (TeamsKnown) { all["TeamA"] = TeamA; all["TeamB"] = TeamB; all["ScoreA"] = ScoreA; all["ScoreB"] = ScoreB; } return all;
    }

    /// <summary>Reads what <see cref="ToJson"/> wrote. Anything else is a <see cref="FormatException"/>.</summary>
    public static DemoMatch FromJson(Json.Map m)
    {
        static double Number(object? v) => v switch { double d => d, long l => l, int i => i, _ => throw new FormatException("A number is missing") };
        static string Text(object? v) => v as string ?? throw new FormatException("A text is missing");
        static Dictionary<string, T> Pairs<T>(Json.Map? from, Func<object?, T> read) => from == null ? throw new FormatException("A list is missing") : from.Keys.ToDictionary(k => k, k => read(from[k]));
        if (m.Items("Rounds").Count == 0) throw new FormatException("A match without rounds");
        return new DemoMatch
        {
            TeamsKnown = m.Text("TeamA") != null && m.Text("TeamB") != null, TeamA = m.Text("TeamA") ?? "", TeamB = m.Text("TeamB") ?? "", ScoreA = (int)(m.Number("ScoreA") ?? 0), ScoreB = (int)(m.Number("ScoreB") ?? 0),
            LastTick = (int)Number(m["LastTick"]), Map = Text(m["Map"]), TickRate = Number(m["TickRate"]), Recorder = Text(m["Recorder"]), Players = Pairs(m.Child("Players"), Text),
            Rounds = m.Items("Rounds").Maps.Select(r =>
            {
                Json.List effects = r.Items("Effects"), kills = r.Items("Kills");
                if (effects.Count % 3 != 0 || kills.Count % 2 != 0) throw new FormatException("A list has the wrong length");
                return new MatchRound
                {
                    Number = (int)Number(r["Number"]), From = Number(r["From"]), To = Number(r["To"]), BuyT = (int)Number(r["BuyT"]), BuyCt = (int)Number(r["BuyCt"]), EconomyT = Text(r["EconomyT"]), EconomyCt = Text(r["EconomyCt"]),
                    Present = new HashSet<string>(r.Items("Present").Select(Text)), Shots = r.Items("Shots").Select(n => (int)Number(n)).ToList(), Deaths = Pairs(r.Child("Deaths"), Number), Kills = Enumerable.Range(0, kills.Count / 2).Select(i => (Text(kills[2 * i]), Number(kills[2 * i + 1]))).ToList(), Victims = r.Items("Victims").Select(Text).ToList(),
                    Effects = Enumerable.Range(0, effects.Count / 3).Select(i => new Effect(Enum.TryParse(Text(effects[3 * i]), out Grenade kind) ? kind : throw new FormatException("An unknown grenade"), Number(effects[3 * i + 1]), Number(effects[3 * i + 2]))).ToList()
                };
            }).ToList()
        };
    }
}
