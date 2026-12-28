using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>The user's own keys. An empty one means that this service is never asked.</summary>
/// <param name="Off">There can be keys, but the user has turned them off.</param>
public sealed record ProKeys(string PandaScore, string Faceit, bool Off = false) { public static readonly ProKeys None = new("", ""); }

/// <summary>Where a demo came from, as far as the app saw it.</summary>
public sealed record ProOrigin
{
    /// <summary>The name of the downloaded file.</summary>
    public string Download { get; init; } = "";
    /// <summary>The page from which the user downloaded it in the app, and its title. Without a title the app did not see the page.</summary>
    public string Page { get; init; } = "";
    public string PageTitle { get; init; } = "";
    /// <summary>The match for which the user wanted it.</summary>
    public ProMatch? Match { get; init; }
}

/// <summary>
/// Keeps for each professional demo on this PC what is in it and whether a source has confirmed it as a real match, and asks the sources: PandaScore and FACEIT with the user's
/// own keys, and the HLTV page from which the user downloaded it in the app. A confirmed demo loses the word "unverified" in its name. It can be used by several threads.
/// The events come on the thread that checks.
/// </summary>
public sealed class ProRecords
{
    const int Version = 1, MostKept = 1000; public const string Hltv = "HLTV", Panda = "PandaScore", FaceitName = "FACEIT";
    static readonly TimeSpan RenameAgain = TimeSpan.FromMinutes(5);

    readonly Installation at; readonly DemoLibrary library; readonly ProDemos demos; readonly PandaScore panda; readonly Faceit faceit; readonly object gate = new(); readonly SemaphoreSlim one = new(1); Dictionary<string, ProRecord>? kept; string checking = "";

    /// <summary>The state of a demo is another one now.</summary>
    public event Action? Changed;
    /// <summary>A confirmed demo has another name now: the whole old path and the whole new one. It is told before anything else happens.</summary>
    public event Action<string, string>? Renamed;

    public ProRecords(string root, DemoLibrary library, ProDemos demos, PandaScore panda, Faceit faceit) : this(Installation.For(root), library, demos, panda, faceit) { }
    internal ProRecords(Installation at, DemoLibrary library, ProDemos demos, PandaScore panda, Faceit faceit) { this.at = at; this.library = library; this.demos = demos; this.panda = panda; this.faceit = faceit; demos.NowCalled = name => Follow(name); }

    string KeptFile => Path.Combine(at.StateFolder, "pro-demos.json");

    // ---------- the records ----------

    Dictionary<string, ProRecord> Kept()
    {
        if (kept != null) return kept; var all = new Dictionary<string, ProRecord>(StringComparer.OrdinalIgnoreCase);
        try { if (File.Exists(KeptFile) && Json.Parse(File.ReadAllText(KeptFile)) is Json.Map m) foreach (ProRecord r in m.Items("Demos").Maps.Select(ProRecord.From)) if (r.File.Length > 0) all[r.File] = r; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { all.Clear(); } // each demo can be checked again
        return kept = all;
    }

    void Save()
    {
        var m = new Json.Map { ["Version"] = Version, ["Demos"] = new Json.List(Kept().Values.OrderByDescending(r => r.LastCheck ?? DateTime.MaxValue).Take(MostKept).Select(r => (object?)r.ToMap())) };
        try { Directory.CreateDirectory(at.StateFolder); SafeFile.Write(KeptFile, new UTF8Encoding(false).GetBytes(m.ToText())); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it is only checked again then
    }

    void Put(ProRecord r, bool tell = true) { lock (gate) { Kept()[r.File] = r; Save(); } if (tell) Changed?.Invoke(); }

    static bool Is(ProRecord r, FileInfo f) => r.Size == f.Length && r.Changed == f.LastWriteTimeUtc.Ticks;
    static ProRecord Fresh(FileInfo f) => new() { File = f.Name, Size = f.Length, Changed = f.LastWriteTimeUtc.Ticks, Reason = "It was not checked yet." };

    /// <summary>What is known about this demo. Its state is <see cref="MatchState.Checking"/> while it is asked about.</summary>
    public ProRecord Of(FileInfo f)
    {
        if (!f.Exists) return new() { File = f.Name, Reason = "This file is not there any more." };
        lock (gate) { ProRecord r = Kept().TryGetValue(f.Name, out ProRecord? known) && Is(known, f) ? known : Fresh(f); return checking.Equals(f.Name, StringComparison.OrdinalIgnoreCase) ? r with { State = MatchState.Checking } : r; }
    }

    /// <summary>The demo as it is on the disk now. One that the user gave another name keeps its record.</summary>
    ProRecord Take(FileInfo f)
    {
        lock (gate)
        {
            if (Kept().TryGetValue(f.Name, out ProRecord? r) && Is(r, f)) return r;
            r = Kept().Values.FirstOrDefault(o => Is(o, f) && !File.Exists(Path.Combine(demos.Folder, o.File))) is ProRecord moved ? moved with { File = f.Name, FormerNames = Names(moved), LastCheck = moved.State == MatchState.Confirmed ? moved.LastCheck : null } : Fresh(f);
            if (r.FormerNames.Count > 0) Kept().Remove(r.FormerNames[r.FormerNames.Count - 1]); Kept()[f.Name] = r; return r;
        }
    }

    static List<string> Names(ProRecord r) => r.FormerNames.Where(n => !n.Equals(r.File, StringComparison.OrdinalIgnoreCase)).Append(r.File).ToList();

    /// <summary>Demos that were just taken in, and where they are from. They are checked with the next <see cref="CheckAll"/>.</summary>
    public void Came(IEnumerable<string> files, ProOrigin origin)
    {
        lock (gate)
        {
            foreach (FileInfo f in files.Select(f => new FileInfo(f)).Where(f => f.Exists))
            {
                ProRecord r = Take(f); if (r.State == MatchState.Confirmed) continue;
                Kept()[f.Name] = r with
                {
                    // the same demo can come again from a place that says less
                    Download = FaceitMatch.IdIn(origin.Download).Length > 0 || r.Download.Length == 0 ? origin.Download : r.Download, Page = r.PageTitle.Length == 0 && origin.Page.Length > 0 || origin.PageTitle.Length > 0 ? origin.Page : r.Page, PageTitle = origin.PageTitle.Length > 0 ? origin.PageTitle : r.PageTitle, MatchId = origin.Match?.Id ?? r.MatchId, Begin = origin.Match?.Begin ?? r.Begin,
                    LastCheck = null, NextCheck = null, Tries = 0, Needs = "", Reason = "It was not checked yet."
                };
            }
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>Where a pro demo is now that had this name or path before. Null when it is still there, or when it is not known.</summary>
    public string? Follow(string file)
    {
        int cut = file.LastIndexOfAny(new[] { '\\', '/' }); string name = file.Substring(cut + 1), folder = cut > 0 ? file.Substring(0, cut) : ""; if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Length == 0 || folder.Length > 0 && !folder.TrimEnd('\\', '/').Equals(demos.Folder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return null;
        if (File.Exists(Path.Combine(demos.Folder, name))) return null; lock (gate) return Kept().Values.Where(r => r.FormerNames.Contains(name, StringComparer.OrdinalIgnoreCase)).Select(r => Path.Combine(demos.Folder, r.File)).FirstOrDefault(File.Exists);
    }

    /// <summary>The name that a demo has now, for results that still have its earlier one. Null when it has the same. The demo itself may be gone since then.</summary>
    public string? NameNow(string name)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || File.Exists(Path.Combine(demos.Folder, name))) return null; lock (gate) return Kept().ContainsKey(name) ? null : Kept().Values.FirstOrDefault(r => r.FormerNames.Contains(name, StringComparer.OrdinalIgnoreCase))?.File;
    }

    /// <summary>What this demo was called before.</summary>
    public IReadOnlyList<string> FormerNamesOf(string file) { if (file.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return Array.Empty<string>(); /* it is just being typed */ lock (gate) return Kept().TryGetValue(Path.GetFileName(file), out ProRecord? r) && Path.GetDirectoryName(file) is string folder && folder.Equals(demos.Folder, StringComparison.OrdinalIgnoreCase) ? r.FormerNames.ToList() : Array.Empty<string>(); }

    /// <summary>When the next check is due. Null when there is nothing that time alone changes.</summary>
    public DateTime? Next
    {
        get { lock (gate) { List<DateTime> all = Kept().Values.Where(r => r.State != MatchState.Confirmed && r.NextCheck != null && File.Exists(Path.Combine(demos.Folder, r.File))).Select(r => r.NextCheck!.Value).ToList(); if (Kept().Values.Any(r => r.NameIsOld)) all.Add(DateTime.UtcNow + RenameAgain); return all.Count > 0 ? all.Min() : null; } }
    }

    // ---------- checking ----------

    /// <summary>What went wrong with a service. It is not asked again in the same round then.</summary>
    sealed class Round { public string Panda = "", Faceit = ""; }

    /// <summary>
    /// Checks the demos that are not confirmed, the newest first. Reading a demo takes a few seconds, so never call it from the window's own thread. It ends with an
    /// <see cref="OperationCanceledException"/> when it is stopped or when a test runs, and what was found until then stays.
    /// </summary>
    /// <param name="all">Also those that are not due, for the start of the app and after a new key.</param>
    /// <param name="only">Only this file, because the user asks for it.</param>
    public async Task CheckAll(ProKeys keys, OwnTools tools, bool all, CancellationToken stop, string? only = null)
    {
        await one.WaitAsync(stop).ConfigureAwait(false); var round = new Round();
        try
        {
            foreach (FileInfo f in demos.Files())
            {
                if (only != null && !f.FullName.Equals(only, StringComparison.OrdinalIgnoreCase)) continue; DateTime now = DateTime.UtcNow; stop.ThrowIfCancellationRequested(); AssertNoTest(only == null); ProRecord r = Take(f);
                if (r.State != MatchState.Confirmed && (all || only != null || r.LastCheck == null || r.NextCheck <= now)) { lock (gate) checking = f.Name; Changed?.Invoke(); try { r = await Check(f, r, keys, tools, round, stop).ConfigureAwait(false); } finally { lock (gate) checking = ""; } Put(r); }
                if (r.NameIsOld) { stop.ThrowIfCancellationRequested(); Rename(r); }
            }
        }
        finally { one.Release(); Changed?.Invoke(); }
    }

    /// <summary>Nothing of this runs beside a test, a recording or a demo that is watched, also when another window of the app started it.</summary>
    /// <param name="orGame">Also not while CS2 is open, because the user can be playing. A demo that the user asks about is checked then too.</param>
    static void AssertNoTest(bool orGame) { if (orGame && Programs.IsRunning("cs2")) throw new OperationCanceledException("CS2 is open"); using TestMark? free = TestMark.Take(0); if (free == null) throw new OperationCanceledException("A test runs"); }

    async Task<ProRecord> Check(FileInfo f, ProRecord r, ProKeys keys, OwnTools tools, Round round, CancellationToken stop)
    {
        DateTime now = DateTime.UtcNow; DemoFacts facts; ProRecord Later(ProRecord of) => r.NextCheck is DateTime due && due > now ? of with { LastCheck = now, NextCheck = due } : of with { LastCheck = now, Tries = r.Tries + 1, NextCheck = ProMatchCheck.NextTime(r.Tries + 1, now) }; // a check in between does not make the next one later
        ProRecord No(string why) => Later(r with { State = MatchState.NotConfirmed, Source = "", Reason = why, Needs = "" });
        try { if (library.Known(f.FullName)?.TeamsKnown != true && !library.CanRead(tools)) return No($"{tools.DemoProgram} is needed to read this demo. It was not found."); facts = DemoFacts.Of(library.Read(f.FullName, tools, stop, true), f.Name, r.Begin, f.LastWriteTimeUtc); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or NotSupportedException or TimeoutException or System.ComponentModel.Win32Exception) { return No($"The demo could not be read: {System.Text.RegularExpressions.Regex.Replace(e.Message, "^The demo could not be (analyzed|read): ", "").TrimEnd('.')}."); }
        r = r with { TeamA = facts.TeamA, TeamB = facts.TeamB, Map = facts.Map, ScoreA = facts.ScoreA, ScoreB = facts.ScoreB, Played = facts.When, PlayedFrom = facts.From }; Put(r); // the page already shows it while a source is asked
        ProRecord Yes(Judgement j, string source) => r with { State = MatchState.Confirmed, Source = source, Reason = j.Reason, Needs = "", LastCheck = now, NextCheck = null, Played = j.Match!.Begin ?? r.Played, PlayedFrom = j.Match.Begin != null ? PlayedFrom.Match : r.PlayedFrom, Page = j.Match.Page.Length > 0 ? j.Match.Page : r.Page };
        if (ProMatchCheck.WrongName(facts) is string wrong) return No($"{wrong} Correct its name if you know that it is this match."); // nobody has to be asked for that

        var against = new List<string>(); bool asked = false; string number = new[] { r.Download, r.File, r.Page }.Select(FaceitMatch.IdIn).FirstOrDefault(n => n.Length > 0) ?? "";
        bool open = facts.TeamA.StartsWith("team_", StringComparison.OrdinalIgnoreCase) && facts.TeamB.StartsWith("team_", StringComparison.OrdinalIgnoreCase), ofFaceit = number.Length > 0 || open; // FACEIT calls the teams of its open matches after a player, and no other source knows those
        if (facts.Named && !open && keys.PandaScore.Length > 0)
        {
            asked = true;
            if (round.Panda.Length == 0) try { Judgement j = await AskPanda(keys.PandaScore, facts, r.MatchId, stop).ConfigureAwait(false); if (j.State == MatchState.Confirmed) return Yes(j, Panda); against.Add(j.Reason); } catch (InvalidOperationException e) { round.Panda = $"{e.Message.TrimEnd('.')}."; }
            if (round.Panda.Length > 0) against.Add(round.Panda);
        }
        if (number.Length > 0 && keys.Faceit.Length > 0)
        {
            asked = true;
            if (round.Faceit.Length == 0) try { Judgement j = await faceit.Match(keys.Faceit, number, stop).ConfigureAwait(false) is SourceMatch m ? ProMatchCheck.Judge(facts, new[] { m }, FaceitName) : new(MatchState.NotConfirmed, "FACEIT does not know the match whose number is in the name of the download."); if (j.State == MatchState.Confirmed) return Yes(j, FaceitName); against.Insert(0, j.Reason); } catch (InvalidOperationException e) { round.Faceit = $"{e.Message.TrimEnd('.')}."; }
            if (round.Faceit.Length > 0) against.Insert(0, round.Faceit);
        }
        if (HltvPage.Read(r.Page, r.PageTitle, at.Hltv) is SourceMatch page) { Judgement j = ProMatchCheck.Judge(facts, new[] { page }, $"The page of {Hltv}"); if (j.State == MatchState.Confirmed) return Yes(j, Hltv); against.Add(j.Reason); }

        stop.ThrowIfCancellationRequested(); if (!facts.Named && !asked) return No(ProMatchCheck.Judge(facts, Array.Empty<SourceMatch>(), "").Reason + (number.Length > 0 && keys.Faceit.Length == 0 ? " A FACEIT key would help, because the number of the match is known." : ""));
        if (asked) return No(string.Join(" ", against)); against.Add(keys.Off ? "The keys are turned off in the settings, so nobody is asked." : ofFaceit && number.Length == 0 && keys.Faceit.Length > 0 ? "This demo is from FACEIT, but the number of its match is not in its name. Download it again here, and the app keeps the number." : ofFaceit ? "This demo is from FACEIT, and there is no FACEIT key to ask with. Choose FACEIT at the top, then Key." : "Nobody can be asked yet, because there is no PandaScore key. It is free: press Key at the top. A demo that you download from its HLTV page in this app is compared with that page.");
        return r with { State = MatchState.NotConfirmed, Source = "", Reason = string.Join(" ", against), Needs = keys.Off || ofFaceit && keys.Faceit.Length > 0 ? "" : ofFaceit ? FaceitName : Panda, LastCheck = now, NextCheck = null }; // only a key changes that, and not the time
    }

    /// <summary>First the days around the match. A demo whose only date is that of the file can be much older, so then all matches of the two teams are looked at.</summary>
    async Task<Judgement> AskPanda(string key, DemoFacts facts, long chosen, CancellationToken stop)
    {
        (DateTime from, DateTime to) = ProMatchCheck.Window(facts)!.Value; List<ProMatch> near = await panda.Between(key, from, to, stop).ConfigureAwait(false); if (near.Any(m => m.Id == chosen)) near.RemoveAll(m => m.Id != chosen);
        Judgement Of(DemoFacts d, List<ProMatch> all) => ProMatchCheck.Judge(d, all.Where(m => m.A != null && m.B != null).Select(SourceMatch.Of).ToList(), Panda); Judgement first = Of(facts, near); if (first.State == MatchState.Confirmed || facts.From != PlayedFrom.File) return first;
        bool Teams(ProMatch m) => ProMatchCheck.SameTeam(m.A?.Name ?? "", facts.TeamA) && ProMatchCheck.SameTeam(m.B?.Name ?? "", facts.TeamB) || ProMatchCheck.SameTeam(m.A?.Name ?? "", facts.TeamB) && ProMatchCheck.SameTeam(m.B?.Name ?? "", facts.TeamA);
        List<ProMatch>? ever = await panda.Of(key, facts.TeamA, stop).ConfigureAwait(false) ?? await panda.Of(key, facts.TeamB, stop).ConfigureAwait(false); if (ever == null) return new(MatchState.NotConfirmed, $"{Panda} knows neither {facts.TeamA} nor {facts.TeamB}.");
        Judgement any = Of(facts with { When = null, From = PlayedFrom.Nothing }, ever); return any.State != MatchState.Confirmed && near.Any(Teams) ? first : any;
    }

    // ---------- the name ----------

    /// <summary>
    /// Takes the word "unverified" out of the name of a confirmed demo. No other file is ever replaced: the name gets a number then. When the file is open, for example
    /// in CS2, it keeps its name and this is tried again later.
    /// </summary>
    void Rename(ProRecord r)
    {
        string from = Path.Combine(demos.Folder, r.File), plain = ProFiles.WithoutMark(r.File), to = Path.Combine(demos.Folder, plain);
        using (TestMark? free = TestMark.Take(0))
        {
            if (free == null) throw new OperationCanceledException("A test runs");
            for (int i = 2; File.Exists(to) || Directory.Exists(to); i++) to = Path.Combine(demos.Folder, $"{Path.GetFileNameWithoutExtension(plain)}-{i}.dem");
            try { File.Move(from, to); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        }
        lock (gate) { Kept().Remove(r.File); Kept()[Path.GetFileName(to)] = r with { File = Path.GetFileName(to), FormerNames = Names(r) }; Save(); }
        library.Moved(from, to); Renamed?.Invoke(from, to); Changed?.Invoke();
    }
}
