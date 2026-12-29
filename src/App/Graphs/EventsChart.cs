using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using ScottPlot;
using SkiaSharp;
using Color = System.Windows.Media.Color;

namespace Cs2Benchmark.App.Graphs;

/// <summary>What happened in a demo as bars and dots, a row for each kind. The ends of the round are lines through all rows.</summary>
sealed class MomentMarks : IPlottable
{
    readonly IReadOnlyList<Moment> moments; readonly Func<MomentKind, int> row; readonly Func<MomentKind, Color> color; readonly SKColor line = Look.Color("Muted").ToSKColor();
    public MomentMarks(IReadOnlyList<Moment> moments, Func<MomentKind, int> row, Func<MomentKind, Color> color) { this.moments = moments; this.row = row; this.color = color; }
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => Array.Empty<LegendItem>();
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;
    public void Render(RenderPack rp)
    {
        rp.CanvasState.Save(); rp.CanvasState.Clip(rp.DataRect);
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill }; using var dash = new SKPaint { IsAntialias = true, Color = line, Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, PathEffect = SKPathEffect.CreateDash(new[] { 4f, 3f }, 0) };
        foreach (Moment m in moments)
        {
            if (m.To < Axes.XAxis.Min || m.From > Axes.XAxis.Max) continue; float from = Axes.GetPixelX(m.From), to = Axes.GetPixelX(m.To);
            if (m.Kind is MomentKind.RoundStart or MomentKind.RoundEnd) { rp.Canvas.DrawLine(from, rp.DataRect.Top, from, rp.DataRect.Bottom, dash); continue; }
            float y = Axes.GetPixelY(row(m.Kind));
            if (m.IsInstant) { fill.Color = color(m.Kind).ToSKColor(); rp.Canvas.DrawCircle(from, y, 4, fill); continue; }
            fill.Color = color(m.Kind).ToSKColor().WithAlpha(150); rp.Canvas.DrawRoundRect(new SKRect(from, y - 5, Math.Max(from + 3, to), y + 5), 3, 3, fill); // two at the same time are darker where they overlap
        }
        rp.CanvasState.Restore();
    }
}

/// <summary>
/// The grenades, the kills and the ends of the round in the measured part of a demo test, over the same time as the frames. A demo test plays one
/// round, so a drop of the FPS can be laid beside the smoke or the fire that was to be seen then.
/// </summary>
sealed class EventsChart : LinkedChart
{
    /// <summary>The rows, from top to bottom.</summary>
    internal static readonly (MomentKind Kind, string Name, string Color)[] Rows = { (MomentKind.Smoke, "Smoke", "Muted"), (MomentKind.Fire, "Fire", "Fire"), (MomentKind.He, "HE", "Alert"), (MomentKind.Flash, "Flash", "Ink"), (MomentKind.Kill, "Kills", "Ink") };
    readonly Func<SavedRun, List<Moment>?> find; List<Moment> moments = new(); int turn; readonly TextBlock which = new() { Style = Look.Style("Caption"), TextTrimming = TextTrimming.CharacterEllipsis }; readonly Border whichBox;

    /// <param name="find">What happened in the measured part of a run, or null when its demo is not known. It is called on another thread.</param>
    public EventsChart(GraphState state, Func<SavedRun, List<Moment>?> find) : base(state, new Thickness(Normal.Left, 30, Normal.Right, Normal.Bottom))
    {
        this.find = find;
        Plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericManual(Rows.Select((r, i) => (double)RowAt(i)).ToArray(), Rows.Select(r => r.Name).ToArray());
        whichBox = new Border { Child = which, Visibility = Visibility.Collapsed, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = System.Windows.VerticalAlignment.Top, Margin = new Thickness(Inset.Left, 8, Inset.Right, 0), IsHitTestVisible = false }; Children.Add(whichBox);
    }

    static int RowAt(int index) => Rows.Length - 1 - index;
    static int RowOf(MomentKind kind) { for (int i = 0; i < Rows.Length; i++) if (Rows[i].Kind == kind) return RowAt(i); return 0; }
    static Color ColorOf(MomentKind kind) => Look.Color(Rows.FirstOrDefault(r => r.Kind == kind).Color ?? "Muted");

    internal IReadOnlyList<Moment> Moments => moments;
    /// <summary>Which run the moments are from, as it is written above them.</summary>
    internal string Which => whichBox.Visibility == Visibility.Visible ? which.Text : "";
    internal Task Reading { get; private set; } = Task.CompletedTask;

    protected override bool HasData => moments.Count > 0;
    protected override (double Bottom, double Top) Heights() => (-0.6, Rows.Length - 0.4);
    protected override void Fill() => Reading = Read();
    protected override void Forget() { turn++; Plot.Clear(); moments = new(); }

    /// <summary>The moments of the first demo run that is shown and whose demo is known. Runs of one set play the same part, so one is enough.</summary>
    async Task Read()
    {
        int now = ++turn; List<Moment>? found = null; SavedRun? of = null; List<SavedRun> demos = State.Runs.Select(r => r.Data.Run).Where(r => r.Test == TestKind.Demo).ToList();
        foreach (SavedRun run in demos) { found = await Task.Run(() => find(run)); if (now != turn) return; if (found != null) { of = run; break; } }
        moments = found ?? new(); Plot.Clear(); whichBox.Visibility = of != null ? Visibility.Visible : Visibility.Collapsed;
        if (of != null)
        {
            which.Text = $"{of.Name}: round {of.Row["Round"]} of {of.Row["Demo"]}. The times are right to about half a second."; Plot.PlottableList.Add(new MomentMarks(moments, RowOf, ColorOf));
            Say(moments.Count == 0 ? "Nothing of this happened in the measured part." : "");
        }
        else Say(State.Runs.Count == 0 ? "" : demos.Count == 0 ? "Only demo tests have events. These runs are from the Dust2 test." : "What happened in the demo of these runs is not known any more, because the demo is gone or was read on another PC.");
        Describe(PanelText.Title(PanelKind.Events), (Said.Length > 0 ? Said : $"{which.Text} " + string.Join(", ", Rows.Select(r => $"{moments.Count(m => m.Kind == r.Kind)} {r.Name.ToLowerInvariant()}"))) + ". " + Keys);
        Redraw(); Follow();
    }

    protected override (string Head, IReadOnlyList<TipRow> Rows)? TipAt(double second)
    {
        List<Moment> at = DemoMoments.At(moments, second, 5 * Pixel); if (at.Count == 0) return null;
        return (Units.Seconds(second), at.Select(m => new TipRow(m.Kind is MomentKind.RoundStart or MomentKind.RoundEnd ? null : ColorOf(m.Kind), m.Name, m.IsInstant ? $"at {Units.Seconds(m.From)}" : $"{Units.Seconds(m.From)} to {Units.Seconds(m.To)}")).ToList());
    }
}
