using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Shell;

/// <summary>
/// Has the demos of professional matches confirmed, with nothing to do for the user: when the app starts, when a demo was taken in, after a new key, and when a check is
/// due. The work is done beside the window. It stops at once when a test, a recording or a demo in CS2 begins, and goes on afterwards. Everything here belongs to the
/// window's own thread.
/// </summary>
sealed class ProChecks
{
    static readonly TimeSpan AfterStart = TimeSpan.FromSeconds(10), Soonest = TimeSpan.FromMinutes(1), Latest = TimeSpan.FromHours(1);

    readonly AppModel model; readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher; readonly DispatcherTimer timer; CancellationTokenSource? running; bool started, every, again, told; string? only; ProKeys last;

    /// <summary>The state of a demo is another one now, or a check begins or ends.</summary>
    public event Action? Changed;
    /// <summary>Done when nothing is checked any more.</summary>
    public Task Done { get; private set; } = Task.CompletedTask;

    public ProChecks(AppModel model)
    {
        this.model = model; last = Keys; timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher); timer.Tick += delegate { timer.Stop(); Go(); };
        model.ProRecords.Changed += () => { if (told || dispatcher.HasShutdownStarted) return; told = true; dispatcher.BeginInvoke(new Action(() => { told = false; Changed?.Invoke(); })); };
        // the settings have the new name before anything else can start with the old one
        model.ProRecords.Renamed += (from, to) => { try { dispatcher.Invoke(() => model.DemoIsNow(from, to)); } catch (TaskCanceledException) { } }; // the window was closed. The next start finds the new name too
        model.QuietChanged += delegate { if (model.IsQuiet) { timer.Stop(); running?.Cancel(); } else if (started || every || again || only != null) Later(TimeSpan.FromSeconds(3)); };
    }

    /// <summary>The keys that may be used. None is used that the user has turned off.</summary>
    ProKeys Keys => !model.Settings.Pro.Tables ? new ProKeys("", "", true) : new ProKeys(Leetify.Show(model.Settings.PandaScoreKey), Leetify.Show(model.Settings.FaceitKey));

    /// <summary>For the start of the app: all demos that are not confirmed. It waits a moment, so that the window is there first.</summary>
    public void Start(TimeSpan? wait = null) { started = every = true; Later(wait ?? AfterStart); }

    /// <summary>For the end of the app.</summary>
    public void Stop() { started = every = again = false; only = null; timer.Stop(); running?.Cancel(); }

    /// <summary>New demos were taken in, or one has to be looked at again.</summary>
    public void Soon() { again = true; Go(); }

    /// <summary>The user wants to know about this demo now.</summary>
    public void Ask(string file) { only = file; Go(); }

    /// <summary>A key can have been added or removed. Then all demos that are not confirmed are asked about again.</summary>
    public void KeysChanged() { ProKeys now = Keys; if (now == last) return; last = now; every = true; running?.Cancel(); Go(); }

    void Later(TimeSpan time) { timer.Stop(); if (dispatcher.HasShutdownStarted) return; timer.Interval = time; timer.Start(); }

    void Go() { if (model.Settings.Pro.Shown && !model.IsQuiet && running == null) Done = Run(); } // without the page nobody is asked anything

    async Task Run()
    {
        bool broken = false;
        do
        {
            bool all = every; string? file = all ? null : only; every = again = false; only = null; ProKeys keys = last = Keys; OwnTools tools = model.Settings.Tools; using var stop = new CancellationTokenSource(); running = stop;
            try { await Task.Run(() => model.ProRecords.CheckAll(keys, tools, all, stop.Token, file)); }
            catch (OperationCanceledException) { if (all) every = true; else if (file != null) only ??= file; else again = true; if (!stop.IsCancellationRequested) broken = true; } // the test of another window runs. It is tried again in a minute
            finally { running = null; }
        }
        while (!broken && !model.IsQuiet && (every || again || only != null) && model.Settings.Pro.Shown);
        if (started && !model.IsQuiet) Later(broken ? Soonest : model.ProRecords.Next is DateTime next ? TimeSpan.FromTicks(Math.Max(Soonest.Ticks, Math.Min(Latest.Ticks, (next - DateTime.UtcNow).Ticks))) : Latest); // new files can also be put into the folder by hand
        Changed?.Invoke();
    }
}
