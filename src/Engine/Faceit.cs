using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// The rankings and matches on FACEIT, from its official Data API with the user's own key. It does not download demos: that needs an extra permission, for which FACEIT
/// takes no applications at the moment (https://docs.faceit.com/getting-started/Guides/download-api/). A person can download them on the page of the match.
/// </summary>
public sealed class Faceit : IDisposable
{
    public const string KeyPage = "https://developers.faceit.com/", Home = "https://www.faceit.com/";
    public const int Top = 10; const int Looked = 5;
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    readonly HttpClient http; readonly object gate = new(); (string Key, DateTime At, IReadOnlyList<FaceitPlayer> Players)? last;

    public Faceit() : this("https://open.faceit.com") { }
    internal Faceit(string address)
    {
        http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate }) { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 10_000_000 }; http.DefaultRequestHeaders.UserAgent.ParseAdd("CS2-Benchmark");
    }

    /// <summary>The best players of every region. An <see cref="InvalidOperationException"/> says in plain words why there are none.</summary>
    public async Task<IReadOnlyList<FaceitPlayer>> Best(string key, CancellationToken stop)
    {
        lock (gate) if (last is { } l && l.Key == key && DateTime.UtcNow - l.At < Fresh) return l.Players;
        List<string> regions = (await Ask(key, "/data/v4/games/cs2", stop).ConfigureAwait(false) ?? new Json.Map()).Items("regions").Texts.Where(r => Regex.IsMatch(r, @"^\w+\z")).Distinct().ToList(); if (regions.Count == 0) throw new InvalidOperationException("FACEIT names no regions for CS2");
        Json.Map?[] lists = await Task.WhenAll(regions.Select(r => Ask(key, $"/data/v4/rankings/games/cs2/regions/{r}?offset=0&limit={Top}", stop))).ConfigureAwait(false);
        List<FaceitPlayer> all = regions.Zip(lists, (r, l) => l == null ? new List<FaceitPlayer>() : FaceitPlayer.Ranking(l, r).Take(Top).ToList()).SelectMany(p => p).ToList(); // a region without a ranking is left out
        lock (gate) last = (key, DateTime.UtcNow, all); return all;
    }

    /// <summary>The newest match of a player that has a demo, and how many newer ones have none. Null when there is none in the last month, which is as long as FACEIT keeps them.</summary>
    public async Task<(FaceitMatch? Match, int Without)> Latest(string key, string player, CancellationToken stop)
    {
        Json.Map? history = await Ask(key, $"/data/v4/players/{Uri.EscapeDataString(player)}/history?game=cs2&offset=0&limit={Looked}", stop).ConfigureAwait(false); int without = 0; if (history == null) return (null, 0);
        foreach (string id in FaceitMatch.FinishedIds(history)) { if (await Ask(key, $"/data/v4/matches/{Uri.EscapeDataString(id)}", stop).ConfigureAwait(false) is Json.Map m && FaceitMatch.From(m) is { HasDemo: true, Page.Length: > 0 } match) return (match, without); without++; }
        return (null, without);
    }

    /// <summary>A match with its players, maps and rounds. Null when FACEIT does not know it.</summary>
    public async Task<SourceMatch?> Match(string key, string id, CancellationToken stop) => await Ask(key, $"/data/v4/matches/{Uri.EscapeDataString(id)}", stop).ConfigureAwait(false) is Json.Map m ? FaceitMatch.Source(m) : null;

    /// <summary>The next question is really asked.</summary>
    public void Forget() { lock (gate) last = null; }

    /// <summary>Null when FACEIT does not know it.</summary>
    async Task<Json.Map?> Ask(string key, string what, CancellationToken stop)
    {
        if (!Regex.IsMatch(key, @"^[\x21-\x7E]+\z")) throw new InvalidOperationException("The FACEIT key has signs in it that cannot be in a key");
        using var ask = new HttpRequestMessage(HttpMethod.Get, what); ask.Headers.TryAddWithoutValidation("Authorization", $"Bearer {key}"); HttpResponseMessage answer;
        try { answer = await http.SendAsync(ask, stop).ConfigureAwait(false); }
        catch (HttpRequestException e) { throw new InvalidOperationException($"FACEIT cannot be reached: {(e.InnerException ?? e).Message}"); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new InvalidOperationException("FACEIT did not answer within 20 seconds"); }
        using (answer)
        {
            switch (answer.StatusCode)
            {
                case HttpStatusCode.OK: break;
                case HttpStatusCode.NotFound: return null;
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden: throw new InvalidOperationException("FACEIT does not accept this key");
                case (HttpStatusCode)429: throw new InvalidOperationException("FACEIT was asked too often. Try again later");
                default: throw new InvalidOperationException($"FACEIT answered with the error {(int)answer.StatusCode}");
            }
            try { return Json.Parse(await answer.Content.ReadAsStringAsync().ConfigureAwait(false)) as Json.Map ?? throw new FormatException("it is something else"); }
            catch (FormatException e) { throw new InvalidOperationException($"FACEIT's answer could not be read: {e.Message}"); }
        }
    }

    public void Dispose() => http.Dispose();
}
