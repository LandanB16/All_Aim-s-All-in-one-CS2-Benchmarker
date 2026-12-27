using System;
using System.Net.Http;
using System.Threading.Tasks;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Engine;

/// <summary>Asks GitHub for the newest release, only when the user presses the button. Nothing about the user or the PC is sent, and nothing is downloaded.</summary>
public static class Updates
{
    const string Address = "https://api.github.com/repos/LandanB16/All_Aim-s-All-in-one-CS2-Benchmarker/releases/latest";

    /// <summary>An <see cref="InvalidOperationException"/> says in plain words why there is no answer.</summary>
    public static Task<Release> Newest() => Newest(Address);

    internal static async Task<Release> Newest(string address)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2_000_000 }; http.DefaultRequestHeaders.UserAgent.ParseAdd("CS2-Benchmark");
        try
        {
            using HttpResponseMessage answer = await http.GetAsync(address).ConfigureAwait(false); if (!answer.IsSuccessStatusCode) throw new InvalidOperationException($"GitHub answered with the error {(int)answer.StatusCode}. Try again later");
            return Release.Read(await answer.Content.ReadAsStringAsync().ConfigureAwait(false));
        }
        catch (HttpRequestException e) { throw new InvalidOperationException($"GitHub cannot be reached: {(e.InnerException ?? e).Message}"); }
        catch (OperationCanceledException) { throw new InvalidOperationException("GitHub did not answer within 15 seconds"); }
        catch (FormatException e) { throw new InvalidOperationException($"GitHub's answer could not be read: {e.Message}"); }
    }
}
