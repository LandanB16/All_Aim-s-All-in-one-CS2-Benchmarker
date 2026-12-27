using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Xunit;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>Stands in for PandaScore. It only knows one key.</summary>
sealed class PretendPandaScore : IDisposable
{
    readonly HttpListener server = new(); public string Address { get; } = $"http://127.0.0.1:{FreePort()}"; public List<string> Asked { get; } = new();
    /// <summary>What is answered to a question that has this text in it.</summary>
    public Dictionary<string, string> Answers { get; } = new();

    /// <summary>Pages for a browser, which has no key. A file is one that is downloaded.</summary>
    public Dictionary<string, (string? Html, byte[]? File)> Pages { get; } = new();

    /// <summary>Windows gives one that no other program uses.</summary>
    static int FreePort() { var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return port; }

    public PretendPandaScore()
    {
        server.Prefixes.Add(Address + "/"); server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                HttpListenerContext c; try { c = await server.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                if (c.Request.Url.AbsolutePath == "/favicon.ico") { c.Response.StatusCode = 404; c.Response.Close(); continue; } // browsers ask for it themselves
                if (Pages.TryGetValue(c.Request.Url.AbsolutePath, out var page)) { byte[] all = page.File ?? Encoding.UTF8.GetBytes(page.Html!); c.Response.ContentType = page.File != null ? "application/octet-stream" : "text/html; charset=utf-8"; if (page.File != null) c.Response.AddHeader("Content-Disposition", $"attachment; filename={Path.GetFileName(c.Request.Url.AbsolutePath)}"); c.Response.ContentLength64 = all.Length; try { c.Response.OutputStream.Write(all, 0, all.Length); c.Response.Close(); } catch (HttpListenerException) { } continue; }
                string what = Uri.UnescapeDataString(c.Request.RawUrl); lock (Asked) Asked.Add(what); c.Response.StatusCode = c.Request.Headers["Authorization"] switch { "Bearer good" => 200, "Bearer busy" => 429, "Bearer broken" => 500, _ => 401 };
                byte[] text = Encoding.UTF8.GetBytes(Answers.Where(a => what.Contains(a.Key)).Select(a => a.Value).FirstOrDefault() ?? "[]"); c.Response.OutputStream.Write(text, 0, text.Length); c.Response.Close();
            }
        });
    }

    public void Dispose() => server.Close();
}

/// <summary>Asking PandaScore, and taking in what the user has downloaded, with Windows' own program that unpacks files.</summary>
[Collection("Windows")]
public sealed class ProDemoTests : IDisposable
{
    readonly TempFolder tmp = new(); readonly Installation at; readonly ProDemos demos; readonly ProMatch final = new() { Id = 9, Status = "finished", Begin = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc), A = new(1, "FURIA", "", Array.Empty<string>()), B = new(2, "Natus Vincere", "NAVI", Array.Empty<string>()) };
    public ProDemoTests() { at = new Installation { ProDemos = tmp["Pro"], Downloads = tmp["downloads"], StateFolder = tmp["state"], SevenZip = tmp["none.exe"] }; Directory.CreateDirectory(at.Downloads); demos = new ProDemos(at); }
    public void Dispose() => tmp.Dispose();

    /// <summary>A .rar file as WinRAR 5 writes it when it does not press anything together.</summary>
    internal static void Rar(string file, params (string Name, string Text)[] files)
    {
        static byte[] Number(long n) { var b = new List<byte>(); for (; n > 127; n >>= 7) b.Add((byte)(n & 127 | 128)); b.Add((byte)n); return b.ToArray(); }
        static byte[] Check(byte[] of) { uint c = 0xFFFFFFFF; foreach (byte b in of) { c ^= b; for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } return BitConverter.GetBytes(~c); }
        static byte[] Block(params byte[][] parts) { byte[] all = parts.SelectMany(p => p).ToArray(), sized = Number(all.Length).Concat(all).ToArray(); return Check(sized).Concat(sized).ToArray(); }
        using FileStream s = File.Create(file); void Write(byte[] b) => s.Write(b, 0, b.Length); Write(new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1A, 7, 1, 0 }); Write(Block(Number(1), Number(0), Number(0)));
        foreach ((string name, string text) in files) { byte[] data = Encoding.ASCII.GetBytes(text), n = Encoding.UTF8.GetBytes(name); Write(Block(Number(2), Number(2), Number(data.Length), Number(4), Number(data.Length), Number(32), Check(data), Number(0), Number(0), Number(n.Length), n)); Write(data); }
        Write(Block(Number(5), Number(0), Number(0)));
    }

    [Fact]
    public void A_package_is_unpacked_and_each_demo_gets_the_name_of_its_match()
    {
        string rar = Path.Combine(at.Downloads, "PGL-furia-vs-natus-vincere-bo5.rar"); Rar(rar, ("furia-vs-natus-vincere-m1-dust2.dem", "one"), ("more/furia-vs-natus-vincere-m2-inferno.dem", "two!"), ("readme.txt", "x"));
        List<string> made = demos.Import(rar, final, CancellationToken.None); string[] names = { "2026-12-13-furia-vs-natus-vincere-m1-dust2.dem", "2026-12-13-furia-vs-natus-vincere-m2-inferno.dem" }; Assert.Equal(names, made.Select(Path.GetFileName)); Assert.Equal("two!", File.ReadAllText(made[1])); Assert.True(File.Exists(rar));
        Assert.Equal(names, demos.Files().Select(f => f.Name)); Assert.Equal(made, demos.Import(rar, final, CancellationToken.None)); Assert.Equal(2, Directory.GetFileSystemEntries(at.ProDemos).Length); // not twice, and nothing is left behind
        string zip = Path.Combine(at.Downloads, "other.zip"); using (ZipArchive z = ZipFile.Open(zip, ZipArchiveMode.Create)) using (var w = new StreamWriter(z.CreateEntry("furia-vs-natus-vincere-m1-dust2.dem").Open())) w.Write("another one");
        Assert.EndsWith("m1-dust2-2.dem", Assert.Single(demos.Import(zip, final, CancellationToken.None))); Assert.Equal("one", File.ReadAllText(made[0])); string plain = Path.Combine(at.Downloads, "Mein Dem\u00F6.dem"); File.WriteAllText(plain, "x"); Assert.EndsWith("mein-demo.dem", demos.Import(plain, null, CancellationToken.None)[0]);
    }

    [Fact]
    public void What_is_wrong_with_a_download_is_said()
    {
        string Fails(string file) => Assert.Throws<InvalidOperationException>(() => demos.Import(file, final, CancellationToken.None)).Message; string none = tmp["none.rar"], junk = tmp["junk.rar"]; Rar(none, ("readme.txt", "x")); File.WriteAllText(junk, "junk");
        Assert.Equal("There is no demo in none.rar", Fails(none)); Assert.StartsWith("junk.rar could not be unpacked: ", Fails(junk)); Assert.EndsWith("install 7-Zip from 7-zip.org", Fails(junk)); Assert.Contains("not there any more", Fails(tmp["gone.rar"])); Assert.StartsWith("Choose a .dem", Fails(tmp.Write("a.txt", "x"))); Assert.Empty(Directory.GetFileSystemEntries(at.ProDemos));
        using var stop = new CancellationTokenSource(); stop.Cancel(); string demo = tmp.Write("a.dem", "x"); Assert.ThrowsAny<OperationCanceledException>(() => demos.Import(demo, null, stop.Token)); Assert.Empty(Directory.GetFileSystemEntries(at.ProDemos));
    }

    [Fact]
    public void Demos_of_FACEIT_are_unpacked()
    {
        byte[] demo = Encoding.ASCII.GetBytes(new string('d', 3_000_000)); string zst = Path.Combine(at.Downloads, "1-a.dem.zst"), gz = Path.Combine(at.Downloads, "1-b.dem.gz"), broken = Path.Combine(at.Downloads, "c.dem.zst"), cut = Path.Combine(at.Downloads, "d.dem.zst"); using (var z = new ZstdSharp.Compressor()) File.WriteAllBytes(zst, z.Wrap(demo).ToArray()); using (var g = new GZipStream(File.Create(gz), CompressionMode.Compress)) g.Write(demo, 0, demo.Length);
        Assert.Equal(new[] { "1-a.dem.zst", "1-b.dem.gz" }, demos.Fresh(DateTime.UtcNow.AddMinutes(-1)).Select(f => f.Name).OrderBy(n => n)); string made = Assert.Single(demos.ImportAs(zst, _ => "2026-12-25-faceit-donk666-mirage.dem", CancellationToken.None)); Assert.EndsWith("2026-12-25-faceit-donk666-mirage.dem", made); Assert.Equal(demo, File.ReadAllBytes(made)); Assert.Equal(demo, File.ReadAllBytes(Assert.Single(demos.Import(gz, null, CancellationToken.None))));
        File.WriteAllText(broken, "this is something else"); File.WriteAllBytes(cut, File.ReadAllBytes(zst).Take((int)new FileInfo(zst).Length / 2).ToArray()); foreach (string f in new[] { broken, cut }) Assert.Equal($"{Path.GetFileName(f)} is damaged. Download it again", Assert.Throws<InvalidOperationException>(() => demos.Import(f, null, CancellationToken.None)).Message); Assert.Equal(2, Directory.GetFileSystemEntries(at.ProDemos).Length);
    }

    [Fact]
    public async Task Ads_are_known_by_the_answer_of_the_DNS()
    {
        using var server = new PretendPandaScore(); server.Pages["/resolve"] = ("{\"Status\":0,\"Answer\":[{\"data\":\"0.0.0.0\"}]}", null); using var ads = new AdFilter(server.Address + "/resolve"); Assert.True(await ads.Blocks("ads.example")); Assert.False(await ads.Blocks("127.0.0.1")); server.Pages.Clear(); Assert.True(await ads.Blocks("ads.example")); Assert.False(await ads.Blocks("other.example")); // no answer is no reason to block
        Assert.False(AdFilter.IsBlocked("{\"Answer\":[{\"data\":\"104.18.41.212\"}]}")); Assert.False(AdFilter.IsBlocked("{\"Status\":3}"));
    }

    [Theory]
    [InlineData(0, "", true)] [InlineData(1, "", true)] [InlineData(3, "", false)] [InlineData(5, "", false)] [InlineData(101, "IE6-P3PSettings/V1: nopolicy=r session=a", true)] [InlineData(101, "IE6-P3PSettings/V1: always=a", false)]
    public void Cookies_are_refused_when_Windows_blocks_them(int template, string text, bool refused) { Assert.Equal(refused, CookieChoice.Rejects(template, text)); CookieChoice.Blocked(); /* can be asked on every PC */ }

    [Fact]
    public async Task FACEIT_is_asked_with_the_key_and_the_newest_match_with_a_demo_is_taken()
    {
        using var server = new PretendPandaScore(); server.Answers["/data/v4/games/cs2"] = "{\"regions\":[\"EU\",\"XX\"]}"; server.Answers["/regions/EU?"] = "{\"items\":[{\"player_id\":\"p\",\"nickname\":\"n\",\"position\":1}]}"; server.Answers["/regions/XX?"] = "{\"items\":[]}";
        server.Answers["/players/p/history"] = "{\"items\":[{\"match_id\":\"new\",\"finished_at\":3},{\"match_id\":\"old\",\"finished_at\":2}]}"; server.Answers["/matches/new"] = "{\"match_id\":\"new\",\"faceit_url\":\"https://www.faceit.com/{lang}/cs2/room/new\"}"; server.Answers["/matches/old"] = "{\"match_id\":\"old\",\"faceit_url\":\"https://www.faceit.com/{lang}/cs2/room/old\",\"demo_url\":[\"x\"]}";
        using var faceit = new Faceit(server.Address); Assert.Equal("n", Assert.Single(await faceit.Best("good", CancellationToken.None)).Name); int asked = server.Asked.Count; await faceit.Best("good", CancellationToken.None); Assert.Equal(asked, server.Asked.Count); (FaceitMatch? match, int without) = await faceit.Latest("good", "p", CancellationToken.None); Assert.Equal(("https://www.faceit.com/en/cs2/room/old", 1), (match!.Page, without));
        Assert.Equal("FACEIT does not accept this key", (await Assert.ThrowsAsync<InvalidOperationException>(() => faceit.Best("bad", CancellationToken.None))).Message); Assert.Contains("signs in it", (await Assert.ThrowsAsync<InvalidOperationException>(() => faceit.Best("a b", CancellationToken.None))).Message);
    }

    [Fact]
    public void Only_finished_new_downloads_are_looked_at()
    {
        string old = tmp.Write(@"downloads\old.rar", "x"); File.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-2)); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2)); DateTime since = DateTime.UtcNow.AddMinutes(-1);
        foreach (string n in new[] { "a.rar", "b.dem", "c.exe", "d.rar.crdownload", "e.zip", "e.zip.part" }) tmp.Write($@"downloads\{n}", "x"); tmp.Write(@"downloads\empty.rar", ""); Assert.Equal(new[] { "a.rar", "b.dem" }, demos.Fresh(since).Select(f => f.Name).OrderBy(n => n));
        using (File.Open(Path.Combine(at.Downloads, "a.rar"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) Assert.Equal(new[] { "b.dem" }, demos.Fresh(since).Select(f => f.Name));
    }

    /// <summary>Else the player who is in most pro demos would be taken for the user.</summary>
    [Fact]
    public void Pro_demos_are_suggested_but_say_nothing_about_who_the_user_is()
    {
        using var pc = new StandIns(); string pro = Path.Combine(pc.At.ProDemos, "pro.dem"); Directory.CreateDirectory(pc.At.ProDemos); File.WriteAllText(pro, "demo"); Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path);
        var library = new DemoLibrary(pc.At); Assert.Contains(library.Files(), f => f.FullName == pro); library.Read(pro, new(), CancellationToken.None); Assert.NotNull(library.Known(pro)); Assert.Empty(library.All);
    }

    [Fact]
    public async Task PandaScore_is_asked_with_the_key_and_every_refusal_is_explained()
    {
        using var server = new PretendPandaScore(); server.Answers["/tournaments/past"] = $"[{ProTests.Stage(1, 7, "PGL", "Major Singapore 2026", "Playoffs", "2026-12-10T02:00:00Z", "2026-12-13T14:00:00Z")}]"; server.Answers["filter[serie_id]=7"] = $"[{ProTests.Match(9, ProTests.Furia, ProTests.Navi, "2026-12-13T09:00:00Z", "finished", 3, 1, 1, 5)}]";
        using var panda = new PandaScore(server.Address); DateTime since = new(2026, 11, 24, 0, 0, 0, DateTimeKind.Utc); Task<List<ProEvent>> Ask(string key) => panda.Events(key, since, CancellationToken.None);
        Assert.Equal("PGL Major Singapore 2026", Assert.Single(await Ask("good")).Name); Assert.Equal(3, server.Asked.Count); Assert.Contains(server.Asked, a => a.Contains("range[end_at]=2026-11-24T00:00:00Z,")); await Ask("good"); Assert.Equal(3, server.Asked.Count); panda.Forget(); await Ask("good"); Assert.Equal(6, server.Asked.Count);
        Assert.Equal("3 : 1", Assert.Single(await panda.Matches("good", 7, CancellationToken.None)).Score);
        foreach ((string key, string says) in new[] { ("bad", "does not accept"), ("busy", "too often"), ("broken", "error 500"), ("a\nb", "cannot be in a key") }) Assert.Contains(says, (await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(key))).Message);
        server.Answers["/tournaments/past"] = "{}"; panda.Forget(); Assert.Contains("could not be read", (await Assert.ThrowsAsync<InvalidOperationException>(() => Ask("good"))).Message);
    }
}
