using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.App.Parts;

/// <summary>
/// The rounds of the chosen demo, the heaviest first, with what was measured and why a round stands where it does. Measuring them is a preparation that is done once for a demo, so it
/// begins here and not with the button that starts a test.
/// </summary>
sealed class HeavyRounds : StackPanel
{
    const int Few = 5;
    readonly TextBlock state = new() { Style = Look.Style("Note"), FontSize = 14, LineHeight = 20, Margin = new Thickness(0, 4, 0, 8) }, why = new() { Style = Look.Style("Note"), FontSize = 14, LineHeight = 20, Margin = new Thickness(0, 6, 0, 0) }, time = new() { Style = Look.Style("Note"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
    readonly Button all = new() { Style = Look.Style("Link"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) }; readonly SecondsView seconds = new() { Margin = new Thickness(0, 12, 0, 0) }; readonly DataGridColumn[] measured; DemoPicker? picker; bool filling, whole;

    internal DataGrid Table { get; } = new() { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column, CanUserSortColumns = false };
    internal Button Go { get; } = new();
    internal string State => state.Text; internal string Why => why.Text;

    /// <summary>The user wants the rounds to be measured.</summary>
    public event Action? Wanted;

    public HeavyRounds()
    {
        var head = new TextBlock { Text = "Its heaviest rounds", Style = Look.Style("Plain"), FontWeight = FontWeights.SemiBold }; Help.SetTopic(head, "Test.Rounds"); Children.Add(head); Children.Add(state);
        AutomationProperties.SetName(Table, "The heaviest rounds"); DataGridColumn bar = ShareBar.Column("", nameof(Row.Share), 70, nameof(Row.Share)); bar.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
        Table.Columns.Add(Tables.Column("Rank", nameof(Row.Rank), 58, true)); Table.Columns.Add(Tables.Column("Round", nameof(Row.Round), 70, true)); Table.Columns.Add(bar);
        measured = new DataGridColumn[] { Tables.Hint(Tables.Column("10 s peak", nameof(Row.Heavy), 98, true), "The CPU time of a frame in the heaviest 10 seconds of the round. This decides the rank."), Tables.Hint(Tables.Column("Slowest", nameof(Row.Worst), 84, true), "The CPU time that only the slowest frames of these seconds pass"), Tables.Hint(Tables.Column("Usual", nameof(Row.Usual), 76, true), "The CPU time of the frame in the middle of the whole round") };
        foreach (DataGridColumn c in measured) Table.Columns.Add(c); Tables.Choices(Table); Children.Add(Table); Children.Add(all); Children.Add(seconds); Children.Add(why);
        var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) }; row.Children.Add(Go); row.Children.Add(time); Children.Add(row);
        Table.SelectionChanged += delegate { if (filling || Table.SelectedItem is not Row r) return; picker?.ChooseRound(r.Number); Explain(); }; all.Click += delegate { whole = !whole; Fill(); }; Go.Click += delegate { Wanted?.Invoke(); };
        Table.PreviewMouseWheel += (_, e) => { if (e.Handled) return; e.Handled = true; RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent }); }; // the panel around it scrolls
    }

    /// <summary>A round as it stands in the table.</summary>
    internal sealed record Row(RoundFacts Facts)
    {
        static string Ms(double? v) => v is double ms ? Numbers.Show(ms, "0.00") : "-";
        public int Number => Facts.Round; public string Rank => Facts.RankText; public string Round => $"{Facts.Round}"; public double Share => Facts.Share; public string Heavy => Facts.HeavyMs is double ms ? $"{Numbers.Show(ms, "0.00")} ms" : "-"; public string Worst => Ms(Facts.WorstMs); public string Usual => Ms(Facts.UsualMs);
        public override string ToString() => $"Round {Number}, {(Facts.Rank is int r ? $"rank {r}" : "no rank")}, {Facts.Value}"; // what a screen reader says
    }

    public void Connect(DemoPicker picker) { this.picker = picker; picker.Changed += Fill; Fill(); }

    void Fill()
    {
        if (picker?.Match is not DemoMatch match || picker.Rounds is not RoundList list || picker.Part.Test == DemoPart.FullBuy) { Visibility = Visibility.Collapsed; return; }
        Visibility = Visibility.Visible; bool known = list.Basis != RoundBasis.Predicted; foreach (DataGridColumn c in measured) c.Visibility = known ? Visibility.Visible : Visibility.Collapsed; if (state.Text != list.Headline) Look.Tell(state, list.Headline); state.Foreground = Look.Brush(list.Basis == RoundBasis.Old ? "After" : "Muted");
        int chosen = picker.Chosen?.Round.Number ?? 0; List<RoundFacts> shown = list.Rounds.Where((r, i) => whole || i < Few || r.Round == chosen).ToList(); all.Visibility = list.Rounds.Count > Few ? Visibility.Visible : Visibility.Collapsed; all.Content = whole ? $"Show the first {Few}" : $"Show all {list.Rounds.Count} rounds";
        filling = true; List<Row> rows = shown.Select(r => new Row(r)).ToList(); Table.ItemsSource = rows; Table.SelectedItem = rows.FirstOrDefault(r => r.Number == chosen); filling = false;
        (int passes, double minutes) = RoundSchedule.Left(RoundSchedule.Lengths(match, match.Plays(picker.Player) ? picker.Player : ""), list.Basis == RoundBasis.Unfinished ? picker.Ranking!.Passes : Array.Empty<RoundPass>()); int whole0 = (int)Math.Ceiling(minutes);
        Go.Content = list.Basis switch { RoundBasis.Predicted => $"Measure them, {whole0} min", RoundBasis.Unfinished => $"Go on, {whole0} min left", _ => $"Measure again, {whole0} min" }; time.Text = known && list.Basis == RoundBasis.Measured ? "" : passes > 0 ? "Once for each demo. You can stop and go on later." : ""; Explain();
    }

    void Explain()
    {
        RoundFacts? f = picker?.Chosen is UtilityScore s ? picker.Rounds?.Of(s.Round.Number) : null; seconds.Visibility = f?.Seconds.Count > 1 ? Visibility.Visible : Visibility.Collapsed; why.Visibility = f != null ? Visibility.Visible : Visibility.Collapsed; if (f == null) return; seconds.Show(f);
        why.Text = $"{(f.HeavyMs is double ms ? $"Round {f.Round}: {Numbers.Show(ms, "0.00")} ms{(f.ErrorMs is double e ? $", give or take {Numbers.Show(e, "0.00")}" : "")}. " : $"Round {f.Round}. ")}{f.Why}";
    }
}

/// <summary>One round, second by second: how long the CPU worked on a frame, with the heaviest ten seconds bright, and the smokes, fires and shots below it.</summary>
sealed class SecondsView : FrameworkElement
{
    const double Graph = 58, Lane = 15, Names = 52; RoundFacts? facts;
    public SecondsView() { Height = Graph + 3 * Lane + 22; UseLayoutRounding = true; }

    public void Show(RoundFacts f) { facts = f; AutomationProperties.SetName(this, $"Round {f.Round}, second by second"); InvalidateVisual(); }

    FormattedText Text(string text, string color = "Muted") => new(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current.FindResource("Text"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, Look.Brush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext d)
    {
        if (facts is not { Seconds.Count: > 1 } f || ActualWidth < Names + 40) return; IReadOnlyList<double> s = f.Seconds; double w = ActualWidth - Names, step = w / s.Count, most = s.Where(v => !double.IsNaN(v)).DefaultIfEmpty(1).Max(), least = f.HeavyMs != null ? 0.75 * s.Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Min() : 0; if (most <= least) most = least + 1;
        double X(double second) => Names + second * step; bool Heavy(int i) => i >= f.HeavyFrom && i < f.HeavyFrom + RoundRanker.HeavySeconds; double gap = step > 4 ? 1 : 0;
        for (int i = 0; i < s.Count; i++) if (!double.IsNaN(s[i])) { double h = Math.Max(1, (s[i] - least) / (most - least) * Graph); d.DrawRectangle(Look.Brush(Heavy(i) ? "Rim" : "Edge"), null, new Rect(X(i), Graph - h, Math.Max(1, step - gap), h)); }
        if (f.HeavyMs != null) { FormattedText top = Text($"{Numbers.Show(most, "0.0")} ms"); d.DrawText(top, new Point(0, 0)); d.DrawText(Text("CPU"), new Point(0, Graph - 16)); } else d.DrawText(Text("Guess"), new Point(0, Graph - 16));
        int row = 0; foreach ((string name, IReadOnlyList<int> values) in new[] { ("Smokes", f.Smokes), ("Fires", f.Fires), ("Shots", f.Shots) })
        {
            if (name == "Shots" && values.Count == 0) continue; // not known
            double y = Graph + 6 + Lane * row++; d.DrawText(Text(name), new Point(0, y - 2)); int max = values.DefaultIfEmpty(0).Max(); d.DrawRectangle(Look.Brush("Line"), null, new Rect(Names, y + Lane - 5, w, 1));
            for (int i = 0; i < Math.Min(values.Count, s.Count); i++) if (values[i] > 0) { double h = Math.Max(2, (double)values[i] / max * (Lane - 5)); d.DrawRectangle(Look.Brush(Heavy(i) ? "Strong" : "Quiet"), null, new Rect(X(i), y + Lane - 5 - h, Math.Max(1, step - gap), h)); }
        }
        double foot = Graph + 6 + row * Lane; d.DrawText(Text("0:00"), new Point(Names, foot)); string last = $"{s.Count / 60}:{s.Count % 60:00}"; FormattedText end = Text(last); d.DrawText(end, new Point(ActualWidth - end.Width, foot));
        if (f.DiesAt is double dies && dies < s.Count) { d.DrawRectangle(Look.Brush("Alert"), null, new Rect(Math.Round(X(dies)), 0, 1, Graph + row * Lane + 2)); FormattedText t = Text("dies", "Alert"); double x = X(dies) + 4 + t.Width > ActualWidth - end.Width - 6 ? X(dies) - 4 - t.Width : X(dies) + 4; if (x > Names + 34) d.DrawText(t, new Point(x, foot)); }
    }
}
