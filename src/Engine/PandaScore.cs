using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// The events, teams and results of professional CS2, from the official API of PandaScore. Its free plan is enough. Each user has an own key, because a key may not
/// be shared. Nothing about the user or the PC is sent, and the answers stay in memory.
/// </summary>
public sealed class PandaScore : IDisposable
{
    public const string KeyPage = "https://app.pandascore.co/dashboard/main", Home = "https://www.pandascore.co/";
    const int PerPage = 100, MostPages = 10;
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    readonly HttpClient http; readonly object gate = new(); readonly Dictionary<string, (DateTime At, Json.List Items)> kept = new();

    public PandaScore() : this("https://api.pandascore.co") { }
    internal PandaScore(string address)
    {
        http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate }) { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 60_000_000 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CS2-Benchmark");
    }

    /// <summary>All events that run or are planned, and those that ended since then. An <see cref="InvalidOperationException"/> says in plain words why there are none.</summary>
    public async Task<List<ProEvent>> Events(string key, DateTime since, CancellationToken stop)
    {
        static string Day(DateTime t) => t.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        const string Which = "filter[videogame_title]=cs-2&filter[tier]=s,a,b,c"; // the lowest tier has hundreds of small online cups
        Json.List[] parts = await Task.WhenAll(
            All(key, $"/csgo/tournaments/running?{Which}&sort=begin_at", stop), All(key, $"/csgo/tournaments/upcoming?{Which}&sort=begin_at", stop),
            All(key, $"/csgo/tournaments/past?{Which}&range[end_at]={Day(since)},{Day(DateTime.UtcNow.Date.AddDays(1))}&sort=-end_at", stop)).ConfigureAwait(false);
        return ProEvent.From(new Json.List(parts.SelectMany(p => p.Maps).GroupBy(t => t.Id("id")).Select(g => (object?)g.First()))); // one can end between two questions
    }

    /// <summary>The matches of an event, the newest first.</summary>
    public async Task<List<ProMatch>> Matches(string key, long ofEvent, CancellationToken stop) => ProEvent.Matches(await All(key, $"/csgo/matches?filter[serie_id]={ofEvent}&sort=-begin_at", stop).ConfigureAwait(false));

    /// <summary>How many questions in an hour may be asked without the user. The free plan allows 1,000, and the rest is for the tables.</summary>
    const int OwnShare = 400; readonly HourLimit own = new(OwnShare);
    static string Moment(DateTime t) => t.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>
    /// All matches that were planned to begin between these days, also those that were not played. Whole days are asked for, so that demos of the same day need only one question.
    /// A match that runs now is in another list, which is only asked for when it can be in this time.
    /// </summary>
    public async Task<List<ProMatch>> Between(string key, DateTime from, DateTime to, CancellationToken stop)
    {
        to = to.Date.AddDays(1); string time = $"range[scheduled_at]={Moment(from.Date)},{Moment(to)}"; List<ProMatch> all = ProEvent.Matches(await All(key, $"/csgo/matches/past?{time}&sort=-scheduled_at", stop, own).ConfigureAwait(false));
        if (to >= DateTime.UtcNow.AddDays(-1)) all.AddRange(ProEvent.Matches(await All(key, "/csgo/matches/running?sort=begin_at", stop, own).ConfigureAwait(false)));
        return all.GroupBy(m => m.Id).Select(g => g.First()).ToList();
    }

    /// <summary>All matches of a team since CS2 is there, for a demo without a day. Null when PandaScore does not know the team.</summary>
    public async Task<List<ProMatch>?> Of(string key, string team, CancellationToken stop)
    {
        string word = ProMatchCheck.SearchWord(team); if (word.Length == 0) return null;
        List<string> ids = (await All(key, $"/csgo/teams?search[name]={Uri.EscapeDataString(word)}", stop, own).ConfigureAwait(false)).Maps.Where(t => ProMatchCheck.SameTeam(t.Text("name") ?? "", team)).Select(t => t.Id("id")).Where(id => id.Length > 0).ToList(); if (ids.Count == 0) return null;
        return ProEvent.Matches(await All(key, $"/csgo/matches/past?filter[opponent_id]={string.Join(",", ids)}&range[scheduled_at]={Moment(FirstCs2)},{Moment(DateTime.UtcNow.Date.AddDays(1))}&sort=-scheduled_at", stop, own).ConfigureAwait(false));
    }
    static readonly DateTime FirstCs2 = new(2023, 9, 27, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>The next question is really asked.</summary>
    public void Forget() { lock (gate) kept.Clear(); }

    async Task<Json.List> All(string key, string what, CancellationToken stop, HourLimit? limit = null)
    {
        if (!Regex.IsMatch(key, @"^[\x21-\x7E]+\z")) throw new InvalidOperationException("The PandaScore key has signs in it that cannot be in a key");
        string of = $"{key}|{Regex.Replace(what, @"range\[end_at\]=[^&]*", "range")}"; lock (gate) if (kept.TryGetValue(of, out var k) && DateTime.UtcNow - k.At < Fresh) return k.Items;
        var all = new Json.List();
        for (int page = 1; page <= MostPages; page++) { if (limit?.Take(DateTime.UtcNow) == false) throw new InvalidOperationException("The app has asked PandaScore enough for this hour. It goes on later"); Json.List some = await Ask(key, $"{what}&per_page={PerPage}&page={page}", stop).ConfigureAwait(false); all.AddRange(some); if (some.Count < PerPage) break; }
        lock (gate) kept[of] = (DateTime.UtcNow, all); return all;
    }

    async Task<Json.List> Ask(string key, string what, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, what.Replace("[", "%5B").Replace("]", "%5D")); ask.Headers.TryAddWithoutValidation("Authorization", $"Bearer {key}"); HttpResponseMessage answer;
        try { answer = await http.SendAsync(ask, stop).ConfigureAwait(false); }
        catch (HttpRequestException e) { throw new InvalidOperationException($"PandaScore cannot be reached: {(e.InnerException ?? e).Message}"); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new InvalidOperationException("PandaScore did not answer within 30 seconds"); }
        using (answer)
        {
            switch (answer.StatusCode)
            {
                case HttpStatusCode.OK: break;
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden: throw new InvalidOperationException("PandaScore does not accept this key");
                case (HttpStatusCode)429: throw new InvalidOperationException("PandaScore was asked too often. The free plan allows 1,000 questions in an hour. Try again later");
                default: throw new InvalidOperationException($"PandaScore answered with the error {(int)answer.StatusCode}");
            }
            try { return Json.Parse(await answer.Content.ReadAsStringAsync().ConfigureAwait(false)) as Json.List ?? throw new FormatException("it is no list"); }
            catch (FormatException e) { throw new InvalidOperationException($"PandaScore's answer could not be read: {e.Message}"); }
        }
    }

    public void Dispose() => http.Dispose();
}
