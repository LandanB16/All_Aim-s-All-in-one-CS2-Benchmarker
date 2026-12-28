using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Cs2Benchmark.Core;

/// <summary>What a ranking was measured with. A round is later tested with the same, and what has changed since makes the ranking old.</summary>
public sealed record RoundRecipe
{
    /// <summary>The name of the file at that time. It is only shown.</summary>
    public string Demo { get; init; } = "";
    /// <summary>Finds the demo again after it was moved or renamed.</summary>
    public string Key { get; init; } = "";
    public long Size { get; init; }
    public string Date { get; init; } = "";
    /// <summary>The Steam ID of the player whose eyes are used. Empty when it is who lives longest in each round.</summary>
    public string Player { get; init; } = "";
    public string PlayerName { get; init; } = "";
    public int Width { get; init; } = GameSettings.RoundWidth;
    public int Height { get; init; } = GameSettings.RoundHeight;
    /// <summary>The graphics settings that CS2 got, by their names for people.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();
    public string Game { get; init; } = "";
    public string Driver { get; init; } = "";

    /// <summary>The recipe for a demo that is there now.</summary>
    /// <param name="video">The text of cs2_video.txt of the user, before anything is changed in it.</param>
    public static RoundRecipe For(string demo, string player, string playerName, string video, string game, string driver)
    {
        var file = new FileInfo(demo); return OfPc(video, game, driver) with { Demo = file.Name, Key = KeyOf(demo), Size = file.Length, Date = file.LastWriteTime.ToString("yyyy-MM-ddTHH:mm:ss", Numbers.Invariant), Player = player, PlayerName = playerName };
    }

    /// <summary>The same for any demo.</summary>
    public static RoundRecipe OfPc(string video, string game, string driver) { var state = new PcState(); state.AddVideoSettings(GameSettings.ForRounds(video)); return new() { Settings = state.Values.ToDictionary(v => v.Key, v => v.Value), Game = game, Driver = driver }; }

    const int Piece = 65536;
    /// <summary>Made of the length and of three pieces of the file: its beginning, its middle and its end. A demo has hundreds of megabytes, and no two have the same of these.</summary>
    public static string KeyOf(string demo)
    {
        using var s = new FileStream(demo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var sha = SHA256.Create(); using var all = new MemoryStream(); byte[] length = BitConverter.GetBytes(s.Length), piece = new byte[Piece]; all.Write(length, 0, length.Length);
        foreach (long at in new[] { 0, Math.Max(0, s.Length / 2 - Piece / 2), Math.Max(0, s.Length - Piece) }) { s.Position = at; for (int n, had = 0; had < Piece && (n = s.Read(piece, 0, Piece - had)) > 0; had += n) all.Write(piece, 0, n); }
        return BitConverter.ToString(sha.ComputeHash(all.ToArray())).Replace("-", "").Substring(0, 24).ToLowerInvariant();
    }

    /// <summary>What is different now, or null. Something that is not known on one side is not named.</summary>
    /// <param name="now">Without a key it stands for the PC alone, and then the demo and the player are not compared.</param>
    public string? Changed(RoundRecipe now)
    {
        if (now.Key.Length > 0 && Key != now.Key) return "It belongs to another demo"; if (now.Key.Length > 0 && Player != now.Player) return "It was measured from the view of another player";
        var parts = new List<string>(); void Add(string what, string then, string today) { if (then.Length > 0 && today.Length > 0 && then != today) parts.Add($"{what} ({then}, now {today})"); }
        Add("CS2", Game, now.Game); Add("the graphics driver", Driver, now.Driver); Add("the resolution", $"{Width}x{Height}", $"{now.Width}x{now.Height}"); foreach (var s in Settings) if (now.Settings.TryGetValue(s.Key, out string? today)) Add(s.Key, s.Value, today);
        return parts.Count == 0 ? null : $"Changed since: {string.Join(", ", parts)}";
    }

    internal Json.Map ToMap()
    {
        var settings = new Json.Map(); foreach (var s in Settings) settings[s.Key] = s.Value;
        return new() { ["Demo"] = Demo, ["Key"] = Key, ["Size"] = Size.ToString(Numbers.Invariant), ["Date"] = Date, ["Player"] = Player, ["PlayerName"] = PlayerName, ["Width"] = Width, ["Height"] = Height, ["Settings"] = settings, ["Game"] = Game, ["Driver"] = Driver };
    }

    internal static RoundRecipe From(Json.Map m)
    {
        string Text(string key) => m.Text(key) ?? throw new FormatException($"The ranking has no {key}"); Json.Map settings = m.Child("Settings") ?? new();
        return new() { Demo = Text("Demo"), Key = Text("Key"), Size = long.TryParse(Text("Size"), out long size) ? size : 0, Date = Text("Date"), Player = Text("Player"), PlayerName = Text("PlayerName"), Width = (int)(m.Number("Width") ?? 0), Height = (int)(m.Number("Height") ?? 0), Settings = settings.Keys.ToDictionary(k => k, k => settings.Text(k) ?? ""), Game = Text("Game"), Driver = Text("Driver") };
    }
}

/// <summary>
/// The measured rounds of a demo. Only the playbacks are saved, and the ranks are made of them again, so a better way to rank also helps old measurements. There is one file for
/// each demo. It has the last finished measurement of each player and one that was stopped after it.
/// </summary>
public sealed class RoundRanking
{
    const int Version = 1;
    public RoundRecipe Recipe { get; }
    /// <summary>When the last playback ended.</summary>
    public string Measured { get; }
    /// <summary>False when it was stopped. The next measurement goes on with it.</summary>
    public bool Finished { get; }
    /// <summary>The rounds that can be measured: those in which the player is.</summary>
    public IReadOnlyList<int> Numbers { get; }
    /// <summary>The round that was played again and again.</summary>
    public int Reference { get; }
    public IReadOnlyList<RoundPass> Passes { get; }
    /// <summary>The heaviest one first. Rounds without a rank are at the end.</summary>
    public IReadOnlyList<RankedRound> Rounds { get; }

    public RoundRanking(RoundRecipe recipe, string measured, bool finished, IReadOnlyList<int> numbers, int reference, IReadOnlyList<RoundPass> passes)
    {
        Recipe = recipe; Measured = measured; Finished = finished; Numbers = numbers; Reference = reference; Passes = passes; Rounds = RoundRanker.Rank(passes, numbers);
    }

    public RankedRound? Heaviest => Rounds.FirstOrDefault(r => r.Rank != null);
    /// <summary>A round that was measured, or null.</summary>
    public RankedRound? Of(int round) => Rounds.FirstOrDefault(r => r.Round == round && r.Passes > 0);

    /// <summary>What has changed since the measurement, or null when it is as new.</summary>
    public string? Old(RoundRecipe now) => Recipe.Changed(now);

    /// <summary>Such as "14 of 22 rounds were measured, 12 of them only once". Empty when it is finished.</summary>
    public string Progress => Finished ? "" : Rounds.Count(r => r.Passes > 0) is int done && Rounds.Count(r => r.Passes == 1) is int once ? $"{done} of {Numbers.Count} rounds were measured{(once > 0 ? $", {(once == done ? "all" : $"{once}")} of them only once" : "")}" : "";

    // ---------- the file ----------

    public const string FolderName = "rounds";
    static string FileOf(string root, string key) => Path.Combine(root, FolderName, key + ".json");

    static List<RoundRanking> All(string file)
    {
        try { return File.Exists(file) && Json.Parse(File.ReadAllText(file)) is Json.Map m && m.Number("Version") == Version ? m.Items("Rankings").Maps.Select(From).ToList() : new(); }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { return new(); } // it can be measured again
    }

    /// <summary>Everything that was measured in this demo, the newest first. Empty when the demo is not there.</summary>
    public static IReadOnlyList<RoundRanking> All(string root, string demo)
    {
        try { return File.Exists(demo) ? All(FileOf(root, RoundRecipe.KeyOf(demo))).OrderByDescending(r => r.Measured, StringComparer.Ordinal).ToList() : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new List<RoundRanking>(); }
    }

    /// <summary>The ranking to show: the finished one, or else the one that was stopped. Null when nothing was measured.</summary>
    /// <param name="player">Null takes the newest one of any player.</param>
    public static RoundRanking? Load(string root, string demo, string? player = null) => Choose(All(root, demo), player);
    public static RoundRanking? Choose(IReadOnlyList<RoundRanking> all, string? player) => all.Where(r => player == null || r.Recipe.Player == player).OrderByDescending(r => r.Finished).FirstOrDefault();

    /// <summary>The measurement that was stopped and can go on, or null.</summary>
    public static RoundRanking? Unfinished(string root, string demo, string player) => All(root, demo).FirstOrDefault(r => !r.Finished && r.Recipe.Player == player);

    /// <summary>Saves it beside those of other players. A finished one takes the place of all earlier ones of its player, and one that was stopped never takes that of a finished one.</summary>
    public void Save(string root)
    {
        string file = FileOf(root, Recipe.Key); Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        IEnumerable<RoundRanking> stay = All(file).Where(r => r.Recipe.Player != Recipe.Player || !Finished && r.Finished);
        string fresh = file + ".new"; using (var s = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None)) { byte[] text = new UTF8Encoding(false).GetBytes(new Json.Map { ["Version"] = Version, ["Rankings"] = new Json.List(stay.Append(this).Select(r => (object?)r.ToMap())) }.ToText()); s.Write(text, 0, text.Length); s.Flush(true); }
        ResultFile.Replace(fresh, file);
    }

    Json.Map ToMap() => new()
    {
        ["Recipe"] = Recipe.ToMap(), ["Measured"] = Measured, ["Finished"] = Finished, ["Numbers"] = new Json.List(Numbers.Select(n => (object?)n)), ["Reference"] = Reference,
        ["Passes"] = new Json.List(Passes.Select(p => (object?)new Json.Map { ["Round"] = p.Round, ["Order"] = p.Order, ["Role"] = p.Role.ToString(), ["At"] = p.At, ["Session"] = p.Session, ["Seconds"] = new Json.List(p.Seconds.SelectMany(s => new object?[] { s.Second, s.Frames, Short(s.CpuMs), Short(s.WorstMs), Short(s.GpuMs), Short(s.GpuBound) })) }))
    };
    static double Short(double v) => Math.Round(v, 5);

    static RoundRanking From(Json.Map m)
    {
        static double Number(object? v) => v switch { double d => d, long l => l, int i => i, _ => throw new FormatException("A number is missing in the ranking") };
        List<RoundPass> passes = m.Items("Passes").Maps.Select(p =>
        {
            double[] s = p.Items("Seconds").Select(Number).ToArray(); if (s.Length % 6 != 0 || !Enum.TryParse(p.Text("Role"), out RoundRole role)) throw new FormatException("A playback in the ranking is damaged");
            return new RoundPass((int)Number(p["Round"]), (int)Number(p["Order"]), role, Number(p["At"]), Enumerable.Range(0, s.Length / 6).Select(i => new RoundSecond((int)s[6 * i], (int)s[6 * i + 1], s[6 * i + 2], s[6 * i + 3], s[6 * i + 4], s[6 * i + 5])).ToList()) { Session = (int)Number(p["Session"]) };
        }).ToList();
        if (passes.Select(p => p.Order).Distinct().Count() != passes.Count) throw new FormatException("The playbacks in the ranking are damaged");
        return new RoundRanking(RoundRecipe.From(m.Child("Recipe") ?? throw new FormatException("The ranking has no recipe")), m.Text("Measured") ?? "", m.Flag("Finished") ?? false, m.Items("Numbers").Select(n => (int)Number(n)).ToList(), (int)Number(m["Reference"]), passes);
    }
}
