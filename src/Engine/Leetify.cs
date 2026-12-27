using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Leetify's official API. It is only asked when the user has entered a key, and only for the user's own matches. Its answers stay in memory: Leetify does not
/// allow keeping them longer than eight hours.
/// </summary>
public sealed class Leetify : IDisposable
{
    public const string KeyPage = "https://leetify.com/app/developer", Home = "https://leetify.com/";
    static readonly TimeSpan Fresh = TimeSpan.FromHours(4);

    readonly HttpClient http; (string For, DateTime At, IReadOnlyList<LeetifyMatch> Matches)? last;

    public Leetify() : this("https://api-public.cs-prod.leetify.com") { }
    internal Leetify(string address)
    {
        http = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 20_000_000 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CS2-Benchmark");
    }

    /// <summary>The last matches of this player. An <see cref="InvalidOperationException"/> says in plain words why there are none.</summary>
    public async Task<IReadOnlyList<LeetifyMatch>> Matches(string key, string steamId, CancellationToken stop)
    {
        if (!Regex.IsMatch(key, @"^[\x21-\x7E]+\z")) throw new InvalidOperationException("The Leetify key has signs in it that cannot be in a key");
        string of = $"{key}|{steamId}"; if (last is { } l && l.For == of && DateTime.UtcNow - l.At < Fresh) return l.Matches;
        using var ask = new HttpRequestMessage(HttpMethod.Get, $"/v3/profile/matches?steam64_id={Uri.EscapeDataString(steamId)}");
        ask.Headers.TryAddWithoutValidation("Authorization", $"Bearer {key}");
        HttpResponseMessage answer;
        try { answer = await http.SendAsync(ask, stop).ConfigureAwait(false); }
        catch (HttpRequestException e) { throw new InvalidOperationException($"Leetify cannot be reached: {(e.InnerException ?? e).Message}"); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new InvalidOperationException("Leetify did not answer within 20 seconds"); }
        using (answer)
        {
            switch (answer.StatusCode)
            {
                case HttpStatusCode.OK: break;
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden: throw new InvalidOperationException("Leetify does not accept this key");
                case HttpStatusCode.NotFound: throw new InvalidOperationException("Leetify has no public profile of your Steam account");
                case (HttpStatusCode)429: throw new InvalidOperationException($"Leetify was asked too often. Try again in {Math.Ceiling(answer.Headers.RetryAfter?.Delta?.TotalSeconds ?? 60)} seconds");
                default: throw new InvalidOperationException($"Leetify answered with the error {(int)answer.StatusCode}");
            }
            List<LeetifyMatch> matches;
            try { matches = LeetifyMatch.Read(await answer.Content.ReadAsStringAsync().ConfigureAwait(false)); }
            catch (FormatException e) { throw new InvalidOperationException($"Leetify's answer could not be read: {e.Message}"); }
            last = (of, DateTime.UtcNow, matches); return matches;
        }
    }

    // ---------- the key, readable only for this Windows user ----------

    public static string Hide(string key) => key.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));

    /// <summary>Empty when it was hidden on another PC or by another user.</summary>
    public static string Show(string hidden)
    {
        try { return hidden.Length == 0 ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(hidden), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is FormatException or CryptographicException) { return ""; }
    }

    public void Dispose() => http.Dispose();
}
