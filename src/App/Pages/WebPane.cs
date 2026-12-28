using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Cs2Benchmark.App.Pages;

/// <summary>
/// Shows a public page of HLTV or FACEIT with the browser that belongs to Windows. The user reads and clicks in it as in any browser: the app reads nothing out of the
/// pages except for the address and the title of the one from which a demo is downloaded, and only answers their question about cookies. Ads are not loaded. It stays on these sites, has no second window and no buttons for signing in, and the app has the buttons to move around. A demo that the user downloads there is handed on. It only runs while it can be seen, so nothing of it is beside a test.
/// </summary>
sealed class WebPane : Border
{
    /// <summary>A part of a site that the user can go around in.</summary>
    /// <param name="Site">Nothing else can be opened.</param>
    internal sealed record Place(string Id, string Address, string Site);

    readonly string data, downloads; readonly AdFilter ads; readonly Func<bool> cookiesBlocked; readonly Func<ProChoice> choice; readonly Dictionary<string, string> last = new(); readonly Grid host = new(); readonly TextBlock where = new() { Style = Look.Style("Note"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis }, note = new() { Style = Look.Style("EmptyText"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
    static bool told; WebView2? view; Place? place; CoreWebView2DownloadOperation? running; bool starting;
    internal Button Back { get; } = Small("Back"); internal Button Forward { get; } = Small("Forward"); internal Button Outside { get; } = Small("Open in browser"); internal Button Size { get; } = Small("Larger");

    /// <summary>A demo was downloaded into this file.</summary>
    public event Action<string>? Downloaded;
    /// <summary>What the download does, and whether that is a problem.</summary>
    public event Action<string, bool>? Said;
    /// <summary>Opens a page in the user's own browser.</summary>
    public event Action<string>? Leaving;
    /// <summary>The user went to another page of the place.</summary>
    public event Action<Place, string>? Moved;
    /// <summary>The page from which the last demo was downloaded, and its title. It can confirm which match the demo is.</summary>
    public (string Address, string Title) From { get; private set; }
    /// <summary>A demo is on its way.</summary>
    public bool Loading => running != null;
    internal CoreWebView2? Browser => view?.CoreWebView2;

    static Button Small(string text) => new() { Content = text, Height = 28, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 8, 0) };

    /// <summary>How many files with ads were not loaded.</summary>
    internal int AdsBlocked { get; private set; }

    /// <param name="data">The folder for cookies.</param>
    /// <param name="cookiesBlocked">Cookies are refused then, else they are accepted.</param>
    public WebPane(string data, string downloads, AdFilter ads, Func<bool> cookiesBlocked, Func<ProChoice> choice)
    {
        this.data = data; this.downloads = downloads; this.ads = ads; this.cookiesBlocked = cookiesBlocked; this.choice = choice; Style = Look.Style("Card"); Padding = new Thickness(1); AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        var line = new DockPanel { Margin = new Thickness(12, 8, 4, 8) }; DockPanel.SetDock(line, Dock.Top); DockPanel.SetDock(Back, Dock.Left); DockPanel.SetDock(Forward, Dock.Left); DockPanel.SetDock(Size, Dock.Right); DockPanel.SetDock(Outside, Dock.Right); foreach (UIElement e in new UIElement[] { Back, Forward, Size, Outside, where }) line.Children.Add(e);
        var all = new DockPanel(); all.Children.Add(line); all.Children.Add(host); host.Children.Add(note); Child = all; Back.IsEnabled = Forward.IsEnabled = false; Back.Click += delegate { if (Browser?.CanGoBack == true) Browser.GoBack(); }; Forward.Click += delegate { if (Browser?.CanGoForward == true) Browser.GoForward(); }; Outside.Click += delegate { if (place != null) Leaving?.Invoke(Now(place)); };
        IsVisibleChanged += delegate { Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) Wake(); else Rest(); })); }; // not while Windows is still telling every part of the page whether it can be seen
    }

    string Now(Place p) => last.TryGetValue(p.Id, out string? address) ? address : p.Address;

    /// <summary>The page where the user was before in this place, or its first one.</summary>
    public void Show(Place p) { if (p == place) return; place = p; where.Text = ""; if (Browser != null) Browser.Navigate(Now(p)); else if (IsVisible) Wake(); }

    public void Home() { if (place is not Place p) return; last.Remove(p.Id); if (Browser != null) Browser.Navigate(p.Address); else if (IsVisible) Wake(); }

    // ---------- while it can be seen ----------

    async void Wake()
    {
        if (view != null) { try { if (Browser?.IsSuspended == true) Browser.Resume(); if (running?.CanResume == true) running.Resume(); } catch (Exception e) when (Gone(e)) { Close(); Wake(); } return; }
        if (place == null || starting) return; starting = true; note.Text = "Opening the page ..."; var fresh = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(20, 20, 22) }; AutomationProperties.SetName(fresh, "Web page");
        try
        {
            if (!told && Loader() is string loader) CoreWebView2Environment.SetLoaderDllFolderPath(loader); told = true; // a second time is an error
            host.Children.Add(fresh); await fresh.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, data)); Prepare(fresh.CoreWebView2); await fresh.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(HideSignIn); if (choice().AnswerCookies) await fresh.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(AnswerCookies.Replace("ACCEPT", cookiesBlocked() ? "false" : "true")); view = fresh; note.Text = "";
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or DllNotFoundException) { Failed(fresh, "Pages cannot be shown here, because the WebView2 runtime of Microsoft is missing on this PC. \"Open in browser\" works without it."); }
        catch (Exception e) when (Gone(e)) { Failed(fresh, $"The page cannot be shown here: {e.Message} \"Open in browser\" works too."); }
        finally { starting = false; }
        if (view == null) return; if (IsVisible) Browser!.Navigate(Now(place)); else Rest();
    }

    /// <summary>The folder of the library that finds the browser: "bin" of the finished app, or where a build puts it.</summary>
    static string? Loader() { string own = AppDomain.CurrentDomain.BaseDirectory; return new[] { Path.Combine(own, "bin"), own, Path.Combine(own, @"runtimes\win-x64\native") }.FirstOrDefault(f => File.Exists(Path.Combine(f, "WebView2Loader.dll"))); }

    static bool Gone(Exception e) => e is COMException or InvalidOperationException or ObjectDisposedException or IOException or UnauthorizedAccessException or ArgumentException;
    void Failed(WebView2 fresh, string why) { host.Children.Remove(fresh); fresh.Dispose(); Look.Tell(note, why); }

    /// <summary>A download waits. Without one, the browser is closed completely.</summary>
    async void Rest()
    {
        if (view == null) return; if (running == null) { Close(); return; }
        try { running.Pause(); await Browser!.TrySuspendAsync(); } catch (Exception e) when (Gone(e)) { Close(); }
    }

    /// <summary>Closes the browser and gives up a download that waits. It starts again when it is seen.</summary>
    public void Stop() { try { running?.Cancel(); } catch (Exception e) when (Gone(e)) { } Close(); }

    void Close() { if (view == null) return; host.Children.Remove(view); view.Dispose(); view = null; running = null; Back.IsEnabled = Forward.IsEnabled = false; }

    // ---------- what the page may do ----------

    void Prepare(CoreWebView2 b)
    {
        CoreWebView2Settings s = b.Settings; s.AreDevToolsEnabled = s.AreHostObjectsAllowed = s.IsWebMessageEnabled = s.IsStatusBarEnabled = s.IsPasswordAutosaveEnabled = s.IsGeneralAutofillEnabled = s.AreDefaultContextMenusEnabled = s.AreDefaultScriptDialogsEnabled = s.AreBrowserAcceleratorKeysEnabled = false;
        b.PermissionRequested += (_, e) => e.State = e.PermissionKind == CoreWebView2PermissionKind.MultipleAutomaticDownloads ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny; /* a match can have several demos, and Start looks at each download */ b.LaunchingExternalUriScheme += (_, e) => e.Cancel = true; b.HistoryChanged += delegate { Back.IsEnabled = b.CanGoBack; Forward.IsEnabled = b.CanGoForward; };
        b.NavigationStarting += (_, e) => { if (Allowed(e.Uri)) return; e.Cancel = true; if (e.IsUserInitiated) Refused(e.Uri); }; b.FrameNavigationStarting += (_, e) => { if (IsSignIn(e.Uri)) e.Cancel = true; };
        b.NewWindowRequested += (_, e) => { e.Handled = true; if (!e.IsUserInitiated) return; if (Allowed(e.Uri)) b.Navigate(e.Uri); else Refused(e.Uri); }; // there is never a second window
        b.SourceChanged += delegate { if (place is not Place p || !At(b.Source, p.Site)) return; last[p.Id] = b.Source; Moved?.Invoke(p, b.Source); }; b.DocumentTitleChanged += delegate { where.Text = b.DocumentTitle; };
        b.ProcessFailed += (_, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Dispatcher.BeginInvoke(new Action(() => { Close(); if (IsVisible) Wake(); })); };
        b.DownloadStarting += (_, e) => Start(e); b.AddWebResourceRequestedFilter("http*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All); b.WebResourceRequested += (_, e) => Filter(b, e);
    }

    async void Filter(CoreWebView2 b, CoreWebView2WebResourceRequestedEventArgs e)
    {
        try
        {
            string address = e.Request.Uri; if (!choice().BlockAds) return; if (place is Place p && At(address, p.Site) || !Uri.TryCreate(address, UriKind.Absolute, out Uri? u)) return;
            using CoreWebView2Deferral wait = e.GetDeferral(); if (!await ads.Blocks(u.Host)) return; e.Response = b.Environment.CreateWebResourceResponse(null, 403, "Blocked", ""); AdsBlocked++;
        }
        catch (Exception x) when (Gone(x)) { } // the page was closed meanwhile
    }

    /// <summary>Presses the button of the usual cookie banners, or one that says the same in a part of the page that is about cookies.</summary>
    const string AnswerCookies = """
        (() => {
          const accept = ACCEPT, done = new WeakSet(); let due = 0;
          const known = accept ? '#CybotCookiebotDialogBodyLevelButtonLevelOptinAllowAll, #CybotCookiebotDialogBodyButtonAccept, #onetrust-accept-btn-handler, #didomi-notice-agree-button, .fc-cta-consent' : '#CybotCookiebotDialogBodyButtonDecline, #onetrust-reject-all-handler, #didomi-notice-disagree-button, .fc-cta-do-not-consent';
          const words = accept ? /^(accept|allow|agree|i agree|i accept|got it)( to)?( all)?( cookies)?$/i : /^((reject|decline|deny|refuse)( all)?( cookies)?|(use |only )*(strictly )?necessary( cookies)?( only)?)$/i;
          const answer = () => {
            due = 0; const about = '[id*=cookie i], [class*=cookie i], [id*=consent i], [class*=consent i]';
            const all = [...document.querySelectorAll(known), ...[...document.querySelectorAll('button, a, [role=button]')].filter(e => words.test((e.textContent || '').trim()) && e.closest(about))];
            const button = all.find(e => !done.has(e) && e.getClientRects().length > 0); if (button) { done.add(button); button.click(); }
          };
          new MutationObserver(() => { if (!due) due = setTimeout(answer, 200); }).observe(document, { childList: true, subtree: true, attributes: true, attributeFilter: ['class', 'style'] }); document.addEventListener('DOMContentLoaded', answer);
        })();
        """;

    /// <summary>Only the site itself, and the files of demos, which are on other computers.</summary>
    bool Allowed(string address) => place is Place p && !IsSignIn(address) && (At(address, p.Site) || Uri.TryCreate(address, UriKind.Absolute, out Uri? u) && u.Scheme == "https" && ProDemos.IsDemo(u.AbsolutePath));
    void Refused(string address) => Said?.Invoke(IsSignIn(address) ? "Signing in is turned off here. \"Open in browser\" shows the page in your own browser." : "Only HLTV and FACEIT can be opened here.", false);

    static readonly string[] SignInHosts = { "accounts.google.com", "appleid.apple.com", "steamcommunity.com", "www.facebook.com", "id.twitch.tv", "discord.com" };
    internal static bool IsSignIn(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? u) && (SignInHosts.Contains(u.Host) || u.Host.StartsWith("accounts.", StringComparison.Ordinal) || Regex.IsMatch(u.AbsolutePath, "/(log-?in|sign-?in|sign-?up|register)(/|$)", RegexOptions.IgnoreCase));

    /// <summary>Takes the buttons for signing in out of sight, also those that come later.</summary>
    const string HideSignIn = """
        (() => {
          const words = /^(log ?in|sign ?in|sign ?up|register|create (an )?account|log ?in ?(or|\/) ?(sign ?up|register))$/i; let due = 0;
          const hide = () => {
            due = 0;
            for (const e of document.querySelectorAll('a, button, [role=button]')) if (words.test((e.textContent || '').trim())) e.style.setProperty('display', 'none', 'important');
            for (const e of document.querySelectorAll('iframe[src*="accounts.google.com"], #credential_picker_container, #g_id_onload')) e.style.setProperty('display', 'none', 'important');
            for (const e of document.querySelectorAll('[role=dialog]')) if (e.querySelector('input[type=password]')) e.style.setProperty('display', 'none', 'important');
          };
          new MutationObserver(() => { if (!due) due = setTimeout(hide, 100); }).observe(document, { childList: true, subtree: true }); document.addEventListener('DOMContentLoaded', hide);
        })();
        """;

    /// <summary>The address belongs to the site or to a part of it, such as "accounts.".</summary>
    internal static bool At(string address, string site) => Uri.TryCreate(address, UriKind.Absolute, out Uri? u) && Uri.TryCreate(site, UriKind.Absolute, out Uri? s) && u.Scheme == s.Scheme && (u.Host == s.Host || u.Host.EndsWith("." + (s.Host.StartsWith("www.", StringComparison.Ordinal) ? s.Host.Substring(4) : s.Host), StringComparison.Ordinal) || "www." + u.Host == s.Host);

    void Start(CoreWebView2DownloadStartingEventArgs e)
    {
        string name = Path.GetFileName(e.ResultFilePath); e.Handled = true; if (!ProDemos.IsDemo(name)) { e.Cancel = true; Said?.Invoke($"{name} is no demo, so it was not downloaded.", true); return; }
        if (running != null) { e.Cancel = true; Said?.Invoke("One demo is already being downloaded. Wait until it is here.", true); return; }
        string file; try { Directory.CreateDirectory(downloads); file = Free(name); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { e.Cancel = true; Said?.Invoke($"The demo could not be saved: {x.Message}", true); return; }
        e.ResultFilePath = file; From = (Browser?.Source ?? "", Browser?.DocumentTitle ?? ""); CoreWebView2DownloadOperation d = running = e.DownloadOperation; long shown = -1;
        void Tell() { long mb = d.BytesReceived >> 20; if (mb == shown) return; shown = mb; Said?.Invoke($"Downloading {name}: {mb} MB{(d.TotalBytesToReceive is ulong all && all > 0 ? $" of {all >> 20} MB" : "")}", false); }
        d.BytesReceivedChanged += delegate { if (running == d) Tell(); }; d.StateChanged += delegate
        {
            if (running != d || d.State == CoreWebView2DownloadState.InProgress || d.CanResume && !IsVisible) return; running = null;
            if (d.State == CoreWebView2DownloadState.Completed) Downloaded?.Invoke(file); else Said?.Invoke($"The download of {name} was broken off. Press download on the page again.", true);
        };
        Tell();
    }

    string Free(string name)
    {
        string end = name.EndsWith(".dem.zst", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".dem.gz", StringComparison.OrdinalIgnoreCase) ? name.Substring(name.LastIndexOf(".dem", StringComparison.OrdinalIgnoreCase)) : Path.GetExtension(name), start = name.Substring(0, name.Length - end.Length), file = Path.Combine(downloads, name);
        for (int i = 2; File.Exists(file); i++) file = Path.Combine(downloads, $"{start} ({i}){end}"); return file;
    }
}
