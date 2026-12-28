using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Pages;

/// <summary>A value as a bar in a table. The number stands beside it.</summary>
sealed class ShareBar : FrameworkElement
{
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(nameof(Share), typeof(double), typeof(ShareBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Between 0 and 1.</summary>
    public double Share { get => (double)GetValue(ShareProperty); set => SetValue(ShareProperty, value); }

    protected override void OnRender(DrawingContext d)
    {
        double y = Math.Round((ActualHeight - 6) / 2); d.DrawRoundedRectangle(Look.Brush("Edge"), null, new Rect(0, y, ActualWidth, 6), 3, 3);
        if (Share > 0) d.DrawRoundedRectangle(Look.Brush("Fire"), null, new Rect(0, y, Math.Max(6, Math.Min(1, Share) * ActualWidth), 6), 3, 3);
    }

    public static DataGridTemplateColumn Column(string head, string property, double width, string sort)
    {
        var bar = new FrameworkElementFactory(typeof(ShareBar)); bar.SetBinding(ShareProperty, new Binding(property)); bar.SetValue(MarginProperty, new Thickness(12, 0, 12, 0)); bar.SetValue(HeightProperty, 20.0);
        return new DataGridTemplateColumn { Header = head, CellTemplate = new DataTemplate { VisualTree = bar }, Width = width, MinWidth = width, SortMemberPath = sort, IsReadOnly = true };
    }
}

/// <summary>A round in the table of rounds.</summary>
sealed class RoundLine
{
    readonly UtilityScore score; readonly RoundFacts facts; readonly double rate; readonly bool someone;
    public RoundLine(UtilityScore score, RoundFacts facts, double rate, bool someone) { this.score = score; this.facts = facts; this.rate = rate; this.someone = someone; }

    /// <summary>The lines of a table, in the order of the demo.</summary>
    public static List<RoundLine> Of(IEnumerable<UtilityScore> scores, RoundList? list, double rate, bool someone) => scores.Select(s => new RoundLine(s, list?.Of(s.Round.Number) ?? new RoundFacts { Round = s.Round.Number }, rate, someone)).ToList();
    /// <summary>What is known about how heavy this round is.</summary>
    public RoundFacts Facts => facts;

    public UtilityScore Rated => score;
    public int Number => score.Round.Number;
    public string RankText => facts.RankText;
    public int RankOrder => facts.Rank is int r ? -r : int.MinValue; // the first click on a head sorts the largest one to the top
    public string Value => facts.Value;
    public string Why => facts.Why;
    /// <summary>The watched player is not in this round, so it cannot be chosen.</summary>
    public bool Absent => !score.Plays;
    public double Share => facts.Share;
    public double Peak => score.Peak;
    public string AtOnce => score.Plays ? score.Grenades() : "Not in this round";
    public double PeakAt => score.PeakSeconds(rate);
    public string When => score.Peak > 0 ? $"{Numbers.Show(PeakAt, "0")} s" : "-";
    public int BuyT => score.Round.BuyT;
    public int BuyCt => score.Round.BuyCt;
    public string T => Buy(BuyT, score.Round.EconomyT);
    public string Ct => Buy(BuyCt, score.Round.EconomyCt);
    public double Lives => !score.Plays ? -1 : score.Survives ? double.MaxValue : (score.Dies - score.Round.From) / rate;
    public string Dies => !someone || !score.Plays ? "-" : score.Survives ? "no" : $"{Numbers.Show(Lives, "0")} s";
    public override string ToString() => score.Plays ? $"Round {Number}, {(facts.Rank is int r ? $"number {r}, " : "")}{(Value == "-" ? "no rank" : Value)}, {AtOnce}" : $"Round {Number}, not in this round"; // what a screen reader says
    static string Buy(int money, string kind) => $"${Numbers.Show(money, "#,0")} {UtilityScore.Economy(kind).Split(' ')[0]}"; // such as "$27,950 full"

    /// <summary>Says whose death the last column shows.</summary>
    public static void SetView(DataGrid table, bool own) => table.Columns[table.Columns.Count - 1].Header = own ? "You die" : "Dies";

    /// <summary>Fills a table with the columns of the rounds.</summary>
    public static void Prepare(DataGrid table)
    {
        AutomationProperties.SetName(table, "Rounds of the demo"); DataGridColumn bar = ShareBar.Column("", nameof(Share), 84, nameof(RankOrder)), when = Tables.Column("When", nameof(When), 60, true, nameof(PeakAt)), t = Tables.Column("T buy", nameof(T), 118, sort: nameof(BuyT)), ct = Tables.Column("CT buy", nameof(Ct), 118, sort: nameof(BuyCt)), grenades = Tables.Column("Most grenades at once", nameof(AtOnce), 0, sort: nameof(Peak), tip: true);
        DataGridColumn dies = Tables.Column("You die", nameof(Dies), 74, sort: nameof(Lives)); grenades.MinWidth = 150; Tables.Choices(table); var row = new Style(typeof(DataGridRow), table.RowStyle); var absent = new DataTrigger { Binding = new Binding(nameof(Absent)), Value = true }; absent.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5)); row.Triggers.Add(absent); table.RowStyle = row; foreach (DataGridColumn c in new[] { Tables.Column("Round", nameof(Number), 74, first: true), Tables.Hint(Tables.Column("Rank", nameof(RankText), 62, true, nameof(RankOrder)), "1 is the heaviest round for the CPU"), Tables.Hint(Tables.Column("CPU time", nameof(Value), 92, true, nameof(RankOrder)), "For a frame in the heaviest 10 seconds of the round. \"predicted\" was not measured: it is a guess from smokes, fires, shots and players"), bar, grenades, when, t, ct, dies }) table.Columns.Add(c);
        // in a narrow window the rank and what was thrown matter most. The longest text for the grenades needs about 230
        Tables.OnWidth(table, wide => { bar.Visibility = wide > 920 ? Visibility.Visible : Visibility.Collapsed; when.Visibility = wide > 835 ? Visibility.Visible : Visibility.Collapsed; t.Visibility = ct.Visibility = wide > 770 ? Visibility.Visible : Visibility.Collapsed; dies.Visibility = wide > 550 ? Visibility.Visible : Visibility.Collapsed; });
    }
}

/// <summary>
/// How many grenades had to be drawn in each second of a round, weighted as in the prediction. The line is the moment with
/// the most.
/// </summary>
sealed class LoadStrip : FrameworkElement
{
    UtilityScore? score; double rate = 64; bool own = true;
    public LoadStrip() { Height = 92; SnapsToDevicePixels = true; }
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this); // else a screen reader does not know that it is there

    /// <summary>What stands at the moment in which the watched player dies.</summary>
    internal string DeathText => own ? "you die" : "dies";

    /// <param name="ownView">The watched player is the user.</param>
    public void Show(UtilityScore? of, double ticks, bool ownView)
    {
        score = of; rate = ticks; own = ownView; InvalidateVisual();
        AutomationProperties.SetName(this, of == null ? "" : $"Load by grenades in round {of.Round.Number}. The most is {of.Grenades()}, {Numbers.Show(of.PeakSeconds(ticks), "0")} seconds after the freeze time");
    }

    static FormattedText Text(string text, string brush) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current.FindResource("Text"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, Look.Brush(brush), 1);

    protected override void OnRender(DrawingContext d)
    {
        if (score == null || ActualWidth < 60) return;
        MatchRound r = score.Round; double length = Math.Max(1, r.To - r.From), low = ActualHeight - 20, top = 20;
        double At(double tick) => Math.Max(0, Math.Min(1, (tick - r.From) / length)) * ActualWidth;
        double[] times = r.Effects.SelectMany(e => new[] { e.From, e.To }).Where(t => t > r.From && t < r.To).Append(r.From).Append(r.To).Distinct().OrderBy(t => t).ToArray();
        double Load(double tick) => r.Effects.Where(e => e.From <= tick && tick < e.To).Sum(e => UtilityScore.Weight(e.Kind));
        double most = Math.Max(1, times.Max(Load));
        var area = new StreamGeometry();
        using (StreamGeometryContext g = area.Open())
        {
            g.BeginFigure(new Point(0, low), true, true);
            for (int i = 0; i + 1 < times.Length; i++) { double y = low - Load(times[i]) / most * (low - top); g.LineTo(new Point(At(times[i]), y), false, false); g.LineTo(new Point(At(times[i + 1]), y), false, false); }
            g.LineTo(new Point(ActualWidth, low), false, false);
        }
        area.Freeze(); d.DrawGeometry(Look.Brush("Coal"), null, area); d.DrawRectangle(Look.Brush("Strong"), null, new Rect(0, low, ActualWidth, 1));
        void Mark(double tick, string text, string brush, double y)
        {
            double x = Math.Round(At(tick)); d.DrawRectangle(Look.Brush(brush), null, new Rect(Math.Min(ActualWidth - 1, x), top - 4, 1, low - top + 4)); FormattedText t = Text(text, brush);
            d.DrawText(t, new Point(Math.Max(0, Math.Min(ActualWidth - t.Width, x - t.Width / 2)), y));
        }
        if (score.Peak > 0) Mark(score.PeakTick, $"{Numbers.Show(score.PeakSeconds(rate), "0")} s", "Ink", 0);
        if (!score.Survives && Math.Abs(At(score.ViewEnds) - At(score.PeakTick)) > 70) Mark(score.ViewEnds, DeathText, "Muted", 0);
        d.DrawText(Text("0 s", "Muted"), new Point(0, low + 3)); FormattedText end = Text($"{Numbers.Show(length / rate, "0")} s", "Muted"); d.DrawText(end, new Point(ActualWidth - end.Width, low + 3));
    }
}
