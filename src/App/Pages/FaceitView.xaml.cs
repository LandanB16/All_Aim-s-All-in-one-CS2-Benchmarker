using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Cs2Benchmark.App.Graphs;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>The ten best players of every region on FACEIT. Each has a button for the demo of the last match.</summary>
partial class FaceitView : UserControl
{
    internal sealed record RegionLine(string Region, int Players) { public string Name => Region.Length == 0 ? "All regions" : FaceitPlayer.RegionName(Region); public override string ToString() => Name; }
    internal sealed record PlayerLine(FaceitPlayer Player)
    {
        public int Place => Player.Place; public string Name => Player.Name; public string Region => FaceitPlayer.RegionName(Player.Region); public string Country => Player.Country; public int Elo => Player.Elo; public int Level => Player.Level;
        public string Ask => $"Get the latest demo of {Name}"; public override string ToString() => $"{Region}, {Place}, {Name}, {Elo}";
    }

    AppModel? model; IReadOnlyList<FaceitPlayer> all = Array.Empty<FaceitPlayer>(); bool loaded, filling; DataGridColumn? region;
    internal KeyForm Key { get; private set; } = null!;
    /// <summary>The user wants the last demo of this player.</summary>
    public event Action<FaceitPlayer>? Wanted;
    /// <summary>Another player is chosen, or the list is another one.</summary>
    public event Action? Changed;
    internal Task Asking { get; private set; } = Task.CompletedTask;

    public FaceitView() => InitializeComponent();

    public void Connect(AppModel model, Action<string> open)
    {
        this.model = model; KeyHost.Child = Key = new KeyForm("FACEIT", "Connect FACEIT to see its best players", "Sign in to FACEIT for developers with your FACEIT account, make an app in the App Studio, and make a client side key under API Keys. Paste it here. It costs nothing and is encrypted on this PC. Do not give it to anybody else.",
            () => model.Settings.Pro.Tables ? model.Settings.FaceitKey : "", key => { model.Settings.FaceitKey = key; model.SaveSettings(); loaded = false; all = Array.Empty<FaceitPlayer>(); }, key => model.Faceit.Best(key, CancellationToken.None), () => open(Faceit.KeyPage));
        Tables.Choices(Regions); Tables.Choices(Players); Regions.Columns.Add(Tables.Column("Region", nameof(RegionLine.Name), first: true)); Regions.Columns.Add(Tables.Column("Players", nameof(RegionLine.Players), 86, true));
        var button = new FrameworkElementFactory(typeof(Button)); button.SetValue(ContentControl.ContentProperty, "Get demo"); button.SetValue(HeightProperty, 26.0); button.SetValue(FontSizeProperty, 12.0); button.SetValue(PaddingProperty, new Thickness(8, 0, 8, 0)); button.SetValue(MarginProperty, new Thickness(6, 0, 10, 0)); button.SetBinding(ToolTipProperty, new Binding(nameof(PlayerLine.Ask))); button.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(PlayerLine.Ask)));
        button.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, _) => { if ((s as FrameworkElement)?.DataContext is PlayerLine l) { Players.SelectedItem = l; Wanted?.Invoke(l.Player); } }));
        region = Tables.Column("Region", nameof(PlayerLine.Region), 132); DataGridColumn country = Tables.Column("Country", nameof(PlayerLine.Country), 82); Tables.OnWidth(Players, wide => country.Visibility = wide > 620 ? Visibility.Visible : Visibility.Collapsed);
        foreach (DataGridColumn c in new[] { Tables.Column("Place", nameof(PlayerLine.Place), 72, first: true), Tables.Column("Player", nameof(PlayerLine.Name), tip: true), region, country, Tables.Hint(Tables.Column("Elo", nameof(PlayerLine.Elo), 70, true), "The points of FACEIT's ranking"), new DataGridTemplateColumn { Header = "Latest match", CellTemplate = new DataTemplate { VisualTree = button }, Width = 118, MinWidth = 118, IsReadOnly = true } }) Players.Columns.Add(c);
        Regions.SelectionChanged += delegate { if (!filling) ShowPlayers(); }; Players.SelectionChanged += delegate { if (!filling) Changed?.Invoke(); }; Key.Changed += delegate { Show(); Load(); Changed?.Invoke(); }; Show();
    }

    public FaceitPlayer? Chosen => Key.Needed ? null : (Players.SelectedItem as PlayerLine)?.Player;

    public void Refresh() { model!.Faceit.Forget(); loaded = false; Load(); }

    /// <summary>Asks only once, until the user wants it again.</summary>
    public void Load() { if (!loaded && !Key.Needed) Asking = Ask(); }

    async Task Ask()
    {
        loaded = true; Say("Asking FACEIT ...");
        try { all = await model!.Faceit.Best(Key.Key, CancellationToken.None); Say("Source: FACEIT"); } catch (InvalidOperationException e) { loaded = false; Say($"{e.Message}.", true); }
        Show();
    }

    void Say(string text, bool problem = false) { Source.Foreground = Look.Brush(problem ? "Alert" : "Muted"); Look.Tell(Source, text); }

    /// <summary>The settings were changed.</summary>
    public void Again() => Show();

    void Show()
    {
        KeyHost.Visibility = Key.Needed ? Visibility.Visible : Visibility.Collapsed; Lists.Visibility = Key.Needed ? Visibility.Collapsed : Visibility.Visible; string? before = (Regions.SelectedItem as RegionLine)?.Region;
        List<RegionLine> lines = all.Count == 0 ? new() : all.GroupBy(p => p.Region).Select(g => new RegionLine(g.Key, g.Count())).OrderBy(l => l.Name).Prepend(new RegionLine("", all.Count)).ToList(); filling = true; Tables.Refill(Regions, lines); Regions.SelectedItem = lines.FirstOrDefault(l => l.Region == before) ?? lines.FirstOrDefault(); filling = false; ShowPlayers();
    }

    void ShowPlayers()
    {
        string of = (Regions.SelectedItem as RegionLine)?.Region ?? "", before = (Players.SelectedItem as PlayerLine)?.Player.Id ?? ""; List<PlayerLine> lines = all.Where(p => of.Length == 0 || p.Region == of).Select(p => new PlayerLine(p)).OrderBy(l => l.Region).ThenBy(l => l.Place).ToList(); region!.Visibility = of.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Head.Text = $"Top {Faceit.Top} {(of.Length == 0 ? "of every region" : $"in {FaceitPlayer.RegionName(of)}")}"; filling = true; Tables.Refill(Players, lines); Players.SelectedItem = lines.FirstOrDefault(l => l.Player.Id == before) ?? lines.FirstOrDefault(); filling = false; Changed?.Invoke();
    }
}
