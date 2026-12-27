using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Cs2Benchmark.Core;
using Microsoft.Win32;

namespace Cs2Benchmark.Engine;

/// <summary>
/// Asks a DNS that filters advertising whether a computer in the web is one for ads. The free one of AdGuard is used: the filter of Cloudflare (1.1.1.2) is against
/// malware and lets ads through. Only this app asks it. The network settings of Windows stay as they are.
/// </summary>
public sealed class AdFilter : IDisposable
{
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 100_000 }; readonly string address; readonly ConcurrentDictionary<string, Task<bool?>> known = new(StringComparer.OrdinalIgnoreCase); DateTime silent;

    /// <param name="address">Where the DNS answers questions in JSON.</param>
    public AdFilter(string address) => this.address = address;

    /// <summary>False too when the DNS does not answer, because then a page with ads is better than none.</summary>
    public async Task<bool> Blocks(string host)
    {
        if (Uri.CheckHostName(host) != UriHostNameType.Dns || host.IndexOf('.') < 0) return false; if (!known.ContainsKey(host) && DateTime.UtcNow < silent) return false;
        bool? answer = await known.GetOrAdd(host, Ask).ConfigureAwait(false); if (answer is bool b) return b; known.TryRemove(host, out _); silent = DateTime.UtcNow.AddMinutes(1); return false;
    }

    async Task<bool?> Ask(string host)
    {
        try { return IsBlocked(await http.GetStringAsync($"{address}?name={Uri.EscapeDataString(host)}&type=A").ConfigureAwait(false)); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or FormatException) { return null; }
    }

    /// <summary>For a computer with ads it gives the address 0.0.0.0.</summary>
    internal static bool IsBlocked(string answer) => (Json.Parse(answer) as Json.Map ?? throw new FormatException("It is no answer")).Items("Answer").Maps.Any(a => a.Text("data") == "0.0.0.0");

    public void Dispose() => http.Dispose();
}

/// <summary>What the user has told Windows about cookies.</summary>
public static class CookieChoice
{
    [DllImport("wininet.dll", CharSet = CharSet.Unicode)] static extern int PrivacyGetZonePreferenceW(int zone, int type, out int template, StringBuilder? text, ref int length);
    const int Internet = 3, NoCookies = 0, High = 1, Custom = 100;

    /// <summary>Cookies are blocked in the Internet Options of Windows or by a rule for Edge, or sites are asked not to track.</summary>
    public static bool Blocked()
    {
        for (int type = 0; type < 2; type++) // cookies of the site itself, and those of others
        {
            var text = new StringBuilder(2048); int length = text.Capacity; try { if (PrivacyGetZonePreferenceW(Internet, type, out int template, text, ref length) == 0 && Rejects(template, text.ToString())) return true; } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        }
        static int Number(RegistryKey root, string key, string name) { try { using RegistryKey? k = root.OpenSubKey(key); return k?.GetValue(name) is int n ? n : 0; } catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return 0; } }
        const string Edge = @"Software\Policies\Microsoft\Edge"; return Number(Registry.CurrentUser, @"Software\Microsoft\Internet Explorer\Main", "DoNotTrack") == 1 || new[] { Registry.CurrentUser, Registry.LocalMachine }.Any(r => Number(r, Edge, "DefaultCookiesSetting") == 2 || Number(r, Edge, "BlockThirdPartyCookies") == 1);
    }

    /// <summary>The levels are those of wininet.h. An own choice is a text, in which "r" is to reject.</summary>
    internal static bool Rejects(int template, string text) => template is NoCookies or High || template >= Custom && Regex.IsMatch(text, @"=r(?:[\s/]|$)");
}
