using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Cs2Benchmark.App.Dialogs;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.App.Pages;

/// <summary>What the left side of the Demos page shows of the video settings. The list has the same ones, and both always say the same.</summary>
sealed record VideoBasics(TextBox Wide, TextBox High, ComboBox Fps, CheckBox Sound, CheckBox Voices, CheckBox XRay, CheckBox KillFeed);

/// <summary>
/// Every setting of a video in one list: those of CS2, of CS Demo Manager, HLAE and FFmpeg, the players, the file, and presets of all of them. A change counts at once. A wrong value is not
/// taken, and <see cref="Wrong"/> names it until it is right.
/// </summary>
partial class RecordSettings : UserControl
{
    /// <summary>The names of the settings that are no <see cref="VideoOption"/>.</summary>
    public const string Size = "size", Rate = "fps", Sound = "sound", Voices = "voices", XRay = "xray", KillFeed = "killFeed", Config = "config", Commands = "commands", Recorder = "recorder", Folder = "folder", FileName = "fileName";
    public const string PresetGroup = "Presets", GameGroup = "Your CS2 settings", PlayerGroup = "Players", PlaceGroup = "Where it is saved";
    const string Other = "Something else ..."; static readonly int[] UsualRates = { 30, 60, 120, 240 };

    sealed record Group(string Name, TextBlock Head, StackPanel Box) { public IEnumerable<SettingRow> Rows => Box.Children.OfType<SettingRow>(); public bool Shown => Head.Visibility == Visibility.Visible; }

    readonly List<Group> groups = new(); readonly Dictionary<string, string> wrong = new(); readonly List<int> rates = new(); readonly Dictionary<string, Action> typing = new(); /* names that are not finished yet */ AppModel model = null!; MainWindow window = null!; VideoBasics basics = null!; bool filling, following, narrow; string folder = "", fileName = ""; (int Width, int Height)? own; VideoName.Facts next = new(); IReadOnlyList<PlayerLook> players = Array.Empty<PlayerLook>();

    internal TextBox ConfigBox { get; } = new(); internal TextBox CommandsBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 76, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(2, 7, 2, 7), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 12.5, MaxLength = 4000 };
    internal TextBox RateBox { get; } = new() { Width = 90, MaxLength = 4 }; internal TextBox FolderBox { get; } = new(); internal TextBox NameBox { get; } = new() { MaxLength = VideoName.Longest }; internal ComboBox RecorderBox { get; } = new() { Width = 230, HorizontalAlignment = HorizontalAlignment.Left }; internal TextBlock RecorderNote { get; } = new() { Style = Look.Style("Note"), Margin = new Thickness(0, 8, 0, 0) };
    internal TextBox PresetName { get; } = new() { MaxLength = VideoPresets.LongestName }; internal Button SavePreset { get; } = new() { Content = "Save", Height = 32, Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
    internal readonly Dictionary<string, Control> Boxes = new(); internal readonly List<(PlayerLook Player, TextBox Name, CheckBox Kills, CheckBox Highlight, CheckBox Voice)> People = new();
    /// <summary>Asks before something is lost: head, text and the answer that goes on. The tests answer it themselves.</summary>
    internal Func<string, string, string, bool> Ask = delegate { return false; };

    public static readonly DependencyProperty FreeProperty = DependencyProperty.Register(nameof(Free), typeof(bool), typeof(RecordSettings), new PropertyMetadata(true, (d, _) => ((RecordSettings)d).ShowOverall()));
    /// <summary>Off while a demo is recorded or watched: then the settings can be read, but not changed.</summary>
    public bool Free { get => (bool)GetValue(FreeProperty); set => SetValue(FreeProperty, value); }

    static readonly DependencyPropertyKey RightKey = DependencyProperty.RegisterReadOnly(nameof(IsRight), typeof(bool), typeof(RecordSettings), new PropertyMetadata(true)); public static readonly DependencyProperty IsRightProperty = RightKey.DependencyProperty;
    /// <summary>Whether a video can be made with what stands in the boxes.</summary>
    public bool IsRight => (bool)GetValue(IsRightProperty);

    /// <summary>Something was changed, or a wrong value was entered or corrected.</summary>
    public event Action? Changed;

    /// <summary>What was changed of the settings of CS Demo Manager and its tools.</summary>
    public VideoOptions Options { get; private set; } = new();
    public IReadOnlyList<PlayerLook> Players => players;
    public int FrameRate { get; private set; } = 60;
    public VideoRecorder Maker => RecorderBox.SelectedIndex == 1 ? VideoRecorder.Game : VideoRecorder.Hlae;
    /// <summary>The last good folder.</summary>
    public string SaveIn => folder;
    /// <summary>The name of the file as the user wrote it, for <see cref="VideoName.Of"/>.</summary>
    public string NamePattern => fileName;
    static string Clean(string path) => path.Trim().Trim('"');

    public RecordSettings()
    {
        InitializeComponent(); CommandsBox.FontFamily = (FontFamily)FindResource("Mono"); Search.TextChanged += delegate { Find(); }; Search.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && Search.Text.Length > 0) { Search.Text = ""; e.Handled = true; } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Search.Focus(); Search.SelectAll(); } };
        // the wheel over a closed list of choices would change the setting by accident
        List.PreviewMouseWheel += (_, e) => { for (DependencyObject? at = e.OriginalSource as DependencyObject; at != null && at != List; at = VisualTreeHelper.GetParent(at)) if (at is ComboBox { IsDropDownOpen: false }) { e.Handled = true; Scroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent }); return; } };
        ResetAll.Click += delegate { if (Ask("Put all video settings back?", "Everything is as at first again, also the size, the folder and the players. Your presets stay.", "Put back")) PutAllBack(); };
        SizeChanged += (_, e) => { if (e.WidthChanged) Fit(e.NewSize.Width < 580); }; Scroll.SizeChanged += delegate { LeaveRoom(); }; List.SizeChanged += delegate { LeaveRoom(); };
        Groups.SelectionChanged += delegate { if (!following && Groups.SelectedItem is string name) GoTo(name); }; Jump.SelectionChanged += delegate { if (!following && Jump.SelectedItem is string name) GoTo(name); }; foreach (ItemsControl list in new ItemsControl[] { Groups, Jump }) list.ItemContainerGenerator.StatusChanged += delegate { MarkGroups(); }; Scroll.ScrollChanged += delegate { Follow(); };
        Groups.KeyDown += (_, e) => { if (e.Key == Key.Enter && Groups.SelectedItem is string name) { e.Handled = true; groups.First(g => g.Name == name).Rows.FirstOrDefault(r => r.IsVisible && r.Box.IsEnabled)?.Box.Focus(); } };
        // CS Demo Manager can have other settings by now
        IsVisibleChanged += delegate { if (!IsVisible || model == null || !Free) return; string before = Values(); Options = DemoVideo.Options(model.Root, Options.ToJson()); if (Values() != before) Told(); else ShowPresets(); };
    }

    string Values() => string.Join("\n", VideoOptions.All.Select(o => Options[o.Key]));

    /// <summary>Makes the list. It is done once, after the page has its own question marks.</summary>
    /// <param name="saved">What <see cref="Choices"/> gave the last time, or null.</param>
    public void Connect(AppModel model, MainWindow window, VideoBasics basics, Json.Map? saved)
    {
        this.model = model; this.window = window; this.basics = basics; own = DemoVideo.OwnSize(model.Root); Ask = (head, text, yes) => QuestionDialog.Ask(window, head, text, yes, "Cancel"); foreach (string s in new[] { "HLAE", "CS2 itself" }) RecorderBox.Items.Add(s);
        foreach (Group g in new[] { PresetGroup, GameGroup, VideoOptions.File, VideoOptions.Sound, VideoOptions.Made, VideoOptions.Seen, VideoOptions.Length, VideoOptions.Recorder, VideoOptions.Program, PlayerGroup, PlaceGroup }.Select(n => new Group(n, new TextBlock { Text = n, Style = Look.Style("Title") }, new StackPanel()))) { groups.Add(g); List.Children.Add(g.Head); List.Children.Add(g.Box); }
        MakeOwn(); foreach (VideoOption o in VideoOptions.All) In(o.Group).Box.Children.Add(Row(o)); // the groups of the options are among the ones above
        // what is set in the file and in the game stands above what the tools can do
        In(VideoOptions.File).Box.Children.Insert(0, SizeRow()); In(VideoOptions.File).Box.Children.Insert(1, RateRow()); In(VideoOptions.Sound).Box.Children.Insert(0, TickRow(Sound, "Game sound", "Record.Sound", basics.Sound, true)); In(VideoOptions.Sound).Box.Children.Insert(1, TickRow(Voices, "Player voices", "Record.Voices", basics.Voices, false));
        In(VideoOptions.Seen).Box.Children.Insert(0, TickRow(XRay, "X-ray", "Record.XRay", basics.XRay, false)); In(VideoOptions.Seen).Box.Children.Insert(1, TickRow(KillFeed, "Hide everything but the kill feed", "Record.KillFeed", basics.KillFeed, false)); In(VideoOptions.Seen).Box.Children.Add(Note("Fixed cameras are not here. They are only in the database of CS Demo Manager, so record with them there.", new Thickness(0, 4, 0, 0)));
        In(VideoOptions.Recorder).Box.Children.Insert(0, RecorderRow()); ShowPlayers(Array.Empty<PlayerLook>()); Load(saved ?? new Json.Map()); Find();
    }

    Group In(string name) => groups.First(g => g.Name == name);
    static TextBlock Note(string text, Thickness margin) => new() { Text = text, Style = Look.Style("Note"), Margin = margin };
    IEnumerable<SettingRow> Rows => groups.SelectMany(g => g.Rows);
    /// <summary>The row of a setting, for the page and the tests.</summary>
    internal SettingRow RowOf(string key) => Rows.First(r => r.Key == key);

    // ---------- what is chosen ----------

    /// <summary>Everything that is set here, as it is saved. A wrong value is not in it, but the last good one.</summary>
    public Json.Map Choices => new() { ["Width"] = basics.Wide.Text.Trim(), ["Height"] = basics.High.Text.Trim(), ["Fps"] = FrameRate, ["Sound"] = basics.Sound.IsChecked == true, ["Voices"] = basics.Voices.IsChecked == true, ["XRay"] = basics.XRay.IsChecked == true, ["OnlyKillFeed"] = basics.KillFeed.IsChecked == true, ["ConfigFile"] = Clean(ConfigBox.Text), ["Commands"] = CommandsBox.Text, ["Folder"] = folder, ["FileName"] = fileName, ["Recorder"] = Maker.ToString(), ["Options"] = Options.ToJson() };

    /// <summary>The same with the value of every option, for the presets.</summary>
    Json.Map Whole { get { Json.Map all = Choices; all["Options"] = Options.Values(); return all; } }

    /// <summary>Shows saved settings. What is missing in them is as at first.</summary>
    void Load(Json.Map saved)
    {
        filling = true; wrong.Clear(); typing.Clear(); Options = DemoVideo.Options(model.Root, saved.Child("Options")); basics.Wide.Text = saved.Text("Width") is { Length: > 0 } wide ? wide : $"{own?.Width ?? 1920}"; basics.High.Text = saved.Text("Height") is { Length: > 0 } high ? high : $"{own?.Height ?? 1080}"; UseRate((int)Math.Max(-1, Math.Min(1001, saved.Number("Fps") ?? 60)));
        basics.Sound.IsChecked = saved.Flag("Sound") ?? true; basics.Voices.IsChecked = saved.Flag("Voices") ?? false; basics.XRay.IsChecked = saved.Flag("XRay") ?? false; basics.KillFeed.IsChecked = saved.Flag("OnlyKillFeed") ?? false; CommandsBox.Text = saved.Text("Commands") ?? ""; RecorderBox.SelectedIndex = saved.Text("Recorder") == nameof(VideoRecorder.Game) ? 1 : 0;
        // autoexec.cfg already ran when CS2 started, but another file can have changed the settings since then
        string wanted = saved.Text("ConfigFile") ?? UsualConfig; ConfigBox.Text = wanted == "autoexec.cfg" ? UsualConfig : wanted;
        folder = DemoVideo.UsualFolder; FolderBox.Text = saved.Text("Folder") ?? folder; if (FolderProblem(FolderBox.Text) is string bad) wrong[Folder] = bad; else folder = FolderBox.Text.Trim(); fileName = saved.Text("FileName") is string name && VideoName.Problem(name) == null ? name.Trim() : ""; NameBox.Text = fileName;
        filling = false; foreach (string key in new[] { Size, Config, VideoOptions.HlaeFile, VideoOptions.HlaeFolder, VideoOptions.FfmpegFile }) LookFor(key); Told();
    }

    string UsualConfig => DemoVideo.UsualConfig(model.Root);

    /// <summary>Everything as at first. Presets stay.</summary>
    internal void PutAllBack() { players = players.Select(p => new PlayerLook(p.SteamId, p.Original)).ToList(); MakePlayers(); Load(new Json.Map()); }

    /// <summary>The first thing that is wrong, with the setting that it is about. Null when a video can be made.</summary>
    public (string Key, string Text)? Wrong
    {
        get
        {
            // what does nothing at the moment cannot be wrong
            foreach (SettingRow r in Rows) if (wrong.TryGetValue(r.Key, out string? text) && r.Idle() == null) return (r.Key, text); return Options.Unfit;
        }
    }

    /// <summary>Such as "MP4, H.264, quality 23, sound AAC, HLAE, saved in Videos\CS2".</summary>
    public string Summary
    {
        get
        {
            string[] places = folder.TrimEnd('\\', '/').Split('\\', '/'); int others = Rows.Count(r => r.IsChanged()) - PlayersChanged; string? preset = model.Settings.Presets.All.FirstOrDefault(p => p.Is(Whole))?.Name;
            return $"{(preset == null ? "" : $"{preset}: ")}{Options.Summary}, {(Maker == VideoRecorder.Hlae ? "HLAE" : "CS2 itself")}, saved in {(places.Length > 2 ? string.Join("\\", places.Skip(places.Length - 2)) : folder)}.{Count(others, "setting", "settings")}{Count(PlayersChanged, "player", "players")}";
        }
    }

    int PlayersChanged => players.Count(p => p.Changed);
    static string Count(int n, string one, string many) => n == 0 ? "" : $" {n} {(n == 1 ? one : many)} changed.";

    // ---------- changes ----------

    /// <param name="except">The setting in whose box the user is just writing.</param>
    void Told(string? except = null)
    {
        if (filling) return; Finish(except); if (wrong.ContainsKey(VideoOptions.Quality)) Check(VideoOptions.Quality, Options.Set(VideoOptions.Quality, ((TextBox)Boxes[VideoOptions.Quality]).Text)); /* another codec can take it */ filling = true; foreach (SettingRow r in Rows) if (r.Key != except && !wrong.ContainsKey(r.Key)) r.Show(); filling = false; ShowStates(); Changed?.Invoke(); ShowPresets();
    }

    /// <summary>Takes a name that was typed and not finished with Enter or by going on. Half a codec is no codec, and taking it would put the speed back.</summary>
    /// <param name="except">The setting that is still being written.</param>
    public void Finish(string? except = null) { foreach (string key in typing.Keys.Where(k => k != except).ToList()) { Action take = typing[key]; typing.Remove(key); take(); } }

    void ShowStates()
    {
        var unfit = Options.Unfit; foreach (SettingRow r in Rows) r.Tell(wrong.TryGetValue(r.Key, out string? what) ? what : r.Key == unfit?.Key ? unfit?.Text : null); SetValue(RightKey, Wrong == null); ShowOverall();
    }

    void Check(string key, string? what) { if (what == null) wrong.Remove(key); else wrong[key] = what; }
    void Take(VideoOption o, string value) { if (filling) return; Check(o.Key, Options.Set(o.Key, value)); if (!wrong.ContainsKey(o.Key)) LookFor(o.Key); Told(o.Key); }

    /// <summary>Whether the file or folder that was chosen is there, and whether a video can have this size.</summary>
    void LookFor(string key)
    {
        if (key == Size) Check(Size, Wide > 0 && High > 0 ? VideoRequest.SizeProblem(Wide, High) : "Size: enter the width and the height");
        if (key == Config) Check(Config, DemoVideo.Missing(model.Root, "", Clean(ConfigBox.Text))); else if (key is VideoOptions.HlaeFile or VideoOptions.HlaeFolder or VideoOptions.FfmpegFile) Check(key, Options.IsChanged(key) ? DemoVideo.Missing(model.Root, key, Options[key]) : null);
    }

    static string? FolderProblem(string text) => text.Trim().IndexOfAny(Path.GetInvalidPathChars()) >= 0 || text.IndexOfAny(new[] { '?', '*' }) >= 0 ? "Folder: Windows does not allow such a name" : !Path.IsPathRooted(text.Trim()) ? @"Choose a folder for the video, such as D:\Videos" : null;

    /// <summary>The usual rates are in the list at the left, and with them the one that was typed here.</summary>
    void UseRate(int rate)
    {
        bool before = filling; filling = true; if (rate is < 1 or > 1000) rate = 60; FrameRate = rate; rates.Clear(); rates.AddRange(UsualRates.Append(rate).Distinct().OrderBy(r => r)); basics.Fps.Items.Clear(); foreach (int r in rates) basics.Fps.Items.Add($"{r} FPS"); basics.Fps.SelectedIndex = rates.IndexOf(rate); filling = before;
    }

    // ---------- the rows ----------

    static Func<bool, string> Before(string standard) => changed => changed ? $"Changed. The standard is {standard}." : "Standard";
    static FrameworkElement Beside(FrameworkElement box, string unit) { var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(box); if (unit.Length > 0) { TextBlock t = Note(unit, new Thickness(10, 0, 0, 0)); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t); } return row; }
    static FrameworkElement With(FrameworkElement box, Button button) { var row = new DockPanel(); DockPanel.SetDock(button, Dock.Right); KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Local); box.SetValue(KeyboardNavigation.TabIndexProperty, 1); button.TabIndex = 2; row.Children.Add(button); row.Children.Add(box); return row; }
    static Button Browse(string name, Action click) { var b = new Button { Content = "Browse", Height = 32, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 0, 12, 0) }; AutomationProperties.SetName(b, name); b.Click += delegate { click(); }; return b; }
    void Back(string key, Action put) { wrong.Remove(key); typing.Remove(key); filling = true; put(); filling = false; LookFor(key); Told(); }
    SettingRow Known(SettingRow row) { Boxes[row.Key] = row.Box; return row; }

    void MakeOwn()
    {
        StackPanel game = In(GameGroup).Box, place = In(PlaceGroup).Box; game.Children.Add(Note(DemoVideo.OwnSettingsNote(model.Root), new Thickness(0, 0, 0, 12)));
        Help.SetTopic(ConfigBox, "Record.Config"); Help.SetTopic(CommandsBox, "Record.Commands"); Help.SetTopic(FolderBox, "Record.Folder"); Help.SetTopic(NameBox, "Record.FileName"); Help.SetTopic(PresetName, "Record.Presets"); Help.SetTopic(RecorderBox, "Record.Recorder");
        ConfigBox.TextChanged += delegate { if (filling) return; LookFor(Config); Told(Config); }; CommandsBox.TextChanged += delegate { Told(Commands); }; ConfigBox.SetValue(AutomationProperties.NameProperty, "Cfg file"); FolderBox.SetValue(AutomationProperties.NameProperty, "Folder for the videos");
        game.Children.Add(Known(new SettingRow(Config, "Cfg file", Help.GetTopic(ConfigBox), ConfigBox, With(ConfigBox, Browse("Choose the cfg file", AskForConfig)), true) { IsChanged = () => Clean(ConfigBox.Text) != UsualConfig, PutBack = () => Back(Config, () => ConfigBox.Text = UsualConfig), Say = Before(UsualConfig.Length > 0 ? UsualConfig : "none") }));
        game.Children.Add(Known(new SettingRow(Commands, "Console commands, one per line", Help.GetTopic(CommandsBox), CommandsBox, CommandsBox, true) { IsChanged = () => CommandsBox.Text.Trim().Length > 0, PutBack = () => Back(Commands, () => CommandsBox.Text = ""), Say = changed => changed ? "Changed. The standard is none." : "Standard: none. For example: cl_drawhud 0" }));
        FolderBox.TextChanged += delegate { if (filling) return; Check(Folder, FolderProblem(FolderBox.Text)); if (!wrong.ContainsKey(Folder)) folder = FolderBox.Text.Trim(); Told(Folder); };
        place.Children.Add(Known(new SettingRow(Folder, "Save in", Help.GetTopic(FolderBox), FolderBox, With(FolderBox, Browse("Choose the folder", AskForFolder)), true) { IsChanged = () => folder != DemoVideo.UsualFolder, PutBack = () => Back(Folder, () => FolderBox.Text = folder = DemoVideo.UsualFolder), Say = Before(DemoVideo.UsualFolder) }));
        NameBox.TextChanged += delegate { if (filling) return; Check(FileName, VideoName.Problem(NameBox.Text)); if (!wrong.ContainsKey(FileName)) fileName = NameBox.Text.Trim(); Told(FileName); };
        var signs = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; foreach ((string sign, string about, _) in VideoName.Parts) { var b = new Button { Content = sign, Style = Look.Style("Link"), FontSize = 12.5, Margin = new Thickness(0, 0, 16, 6), ToolTip = about }; AutomationProperties.SetName(b, $"Put in {sign}: {about}"); b.Click += delegate { int at = NameBox.SelectionStart; NameBox.SelectedText = sign; NameBox.Focus(); NameBox.Select(at + sign.Length, 0); }; signs.Children.Add(b); }
        var naming = new StackPanel(); naming.Children.Add(NameBox); naming.Children.Add(signs); place.Children.Add(Known(new SettingRow(FileName, "File name", Help.GetTopic(NameBox), NameBox, naming, true, string.Join(" ", VideoName.Parts.Select(p => p.Sign))) { IsChanged = () => fileName.Length > 0, PutBack = () => Back(FileName, () => NameBox.Text = fileName = ""), Say = SayName }));
        AutomationProperties.SetName(PresetName, "Name of the preset"); PresetName.TextChanged += delegate { ShowSaving(); }; PresetName.KeyDown += (_, e) => { if (e.Key == Key.Enter && SavePreset.IsEnabled) { e.Handled = true; Save(); } }; SavePreset.Click += delegate { Save(); };
        In(PresetGroup).Box.Children.Add(new SettingRow("presets", "Save these settings under a name", Help.GetTopic(PresetName), PresetName, With(PresetName, SavePreset), true, "preset") { Say = _ => "Such as Discord. The folder and the players are not in it." });
    }

    string SayName(bool changed)
    {
        if (!changed) return "Automatic: what is recorded, the day and the time."; string name = VideoName.Of(fileName, next); return name.Length == 0 ? "Changed. The name of the next video would be empty, so it is automatic." : $"Changed. The next video: {name}";
    }

    /// <summary>What the next video would be, so that its name can be shown.</summary>
    public void ShowNext(VideoName.Facts facts) { if ((next with { Now = facts.Now }) == facts) return; next = facts; if (groups.Count > 0) RowOf(FileName).Tell(wrong.TryGetValue(FileName, out string? what) ? what : null); }

    SettingRow SizeRow()
    {
        TextBox Twin(TextBox of, string name) { var t = new TextBox { Width = 66, MaxLength = of.MaxLength }; AutomationProperties.SetName(t, name); t.SetBinding(TextBox.TextProperty, new Binding(nameof(TextBox.Text)) { Source = of, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }); of.TextChanged += delegate { if (filling) return; LookFor(Size); Told(Size); }; return t; }
        TextBox wide = Twin(basics.Wide, "Width"), high = Twin(basics.High, "Height"); var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(wide); both.Children.Add(new TextBlock { Text = "x", Style = Look.Style("Plain"), Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }); both.Children.Add(high); Boxes["height"] = high; (int w, int h) = own ?? (1920, 1080);
        return Known(new SettingRow(Size, "Size", "Record.Size", wide, both, words: "width height resolution") { IsChanged = () => (Wide, High) != (w, h), PutBack = () => Back(Size, () => (basics.Wide.Text, basics.High.Text) = ($"{w}", $"{h}")), Say = changed => changed ? $"Changed. {(own == null ? "The standard is" : "You play at")} {w} x {h}." : own == null ? "Standard" : "Standard: as you play" });
    }
    int Wide => int.TryParse(basics.Wide.Text, out int n) ? n : 0; int High => int.TryParse(basics.High.Text, out int n) ? n : 0;

    SettingRow RateRow()
    {
        RateBox.TextChanged += delegate { if (filling) return; bool good = int.TryParse(RateBox.Text.Trim(), out int n) && n is >= 1 and <= 1000; Check(Rate, good ? null : "Frames per second: enter a number from 1 to 1000"); if (good) UseRate(n); Told(Rate); };
        basics.Fps.SelectionChanged += delegate { if (filling || basics.Fps.SelectedIndex < 0) return; FrameRate = rates[basics.Fps.SelectedIndex]; wrong.Remove(Rate); Told(); };
        return Known(new SettingRow(Rate, "Frames per second", "Record.Size", RateBox, Beside(RateBox, "FPS"), words: "rate") { Slim = true, Show = () => RateBox.Text = $"{FrameRate}", IsChanged = () => FrameRate != 60, PutBack = () => Back(Rate, () => UseRate(60)), Say = Before("60") });
    }

    SettingRow TickRow(string key, string title, string topic, CheckBox of, bool standard)
    {
        var tick = new CheckBox { Style = Look.Style("Switch") }; tick.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = of, Mode = BindingMode.TwoWay }); of.Checked += delegate { Told(); }; of.Unchecked += delegate { Told(); };
        return Known(new SettingRow(key, title, topic, tick, tick) { Slim = true, IsChanged = () => of.IsChecked == true != standard, PutBack = () => Back(key, () => of.IsChecked = standard), Say = Before(standard ? "on" : "off") });
    }

    SettingRow RecorderRow()
    {
        var both = new StackPanel(); both.Children.Add(RecorderBox); both.Children.Add(RecorderNote); RecorderBox.SelectionChanged += delegate { if (RecorderBox.SelectedIndex >= 0) Told(); };
        return Known(new SettingRow(Recorder, "Record with", Help.GetTopic(RecorderBox), RecorderBox, both, true, "HLAE CS2 itself") { IsChanged = () => Maker != VideoRecorder.Hlae, PutBack = () => Back(Recorder, () => RecorderBox.SelectedIndex = 0), Say = Before("HLAE") });
    }

    /// <summary>One thing that CS Demo Manager, HLAE or FFmpeg can be told.</summary>
    SettingRow Row(VideoOption o)
    {
        (Control box, FrameworkElement editor, Action show) = Editor(o);
        return Known(new SettingRow(o.Key, o.Name, o.Key, box, editor, o.Kind is OptionKind.Text or OptionKind.File or OptionKind.Folder, string.Join(" ", new VideoOptions().Choices(o.Key).Select(c => c.Name)))
        {
            Slim = o.Kind == OptionKind.Switch || o.Kind == OptionKind.Number && o.Unit.Length < 9, Show = show, IsChanged = () => Options.IsChanged(o.Key), Idle = () => Options.Idle(o.Key, Maker), PutBack = () => Back(o.Key, () => Options.Reset(o.Key)), Say = changed => changed ? $"Changed. {(Options.IsOfManager(o.Key) ? "CS Demo Manager has" : "The standard is")} {Options.StandardText(o.Key)}." : Options.IsOfManager(o.Key) ? "As in CS Demo Manager" : "Standard"
        });
    }

    (Control Box, FrameworkElement Editor, Action Show) Editor(VideoOption o)
    {
        switch (o.Kind)
        {
            case OptionKind.Switch: var tick = new CheckBox { Style = Look.Style("Switch") }; tick.Checked += delegate { Take(o, "true"); }; tick.Unchecked += delegate { Take(o, "false"); }; return (tick, tick, () => tick.IsChecked = Options.On(o.Key));
            case OptionKind.Number: var number = new TextBox { Width = 90, MaxLength = 7 }; number.TextChanged += delegate { Take(o, number.Text); }; return (number, Beside(number, o.Unit), () => number.Text = Options[o.Key]);
            case OptionKind.Choice:
                var choice = new ComboBox { Width = 230 }; var typed = new TextBox { Width = 230, MaxLength = 40, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed }; AutomationProperties.SetName(typed, $"{o.Name}, as FFmpeg calls it"); Help.SetTopic(typed, o.Key); if (o.Free) Boxes[$"{o.Key} typed"] = typed;
                var both = new StackPanel(); both.Children.Add(choice); both.Children.Add(typed); IReadOnlyList<(string Value, string Name)> all = Array.Empty<(string, string)>();
                choice.SelectionChanged += delegate { if (filling || choice.SelectedIndex < 0) return; typing.Remove(o.Key); bool own = choice.SelectedIndex >= all.Count; typed.Visibility = own ? Visibility.Visible : Visibility.Collapsed; if (own) { filling = true; typed.Text = Options[o.Key]; filling = false; typed.Focus(); typed.SelectAll(); } else Take(o, all[choice.SelectedIndex].Value); };
                typed.TextChanged += delegate { if (filling) return; typing[o.Key] = () => Take(o, typed.Text); Check(o.Key, VideoOptions.Check(o.Key, typed.Text)); Told(o.Key); }; typed.LostKeyboardFocus += delegate { Told(); }; // what was typed is in the list from now on
                typed.KeyDown += (_, e) => { if (e.Key != Key.Enter) return; e.Handled = true; Told(); if (!wrong.ContainsKey(o.Key)) choice.Focus(); };
                return (choice, both, () => { all = Options.Choices(o.Key); choice.Items.Clear(); foreach ((_, string name) in all) choice.Items.Add(name); if (o.Free) choice.Items.Add(Other); choice.SelectedIndex = Enumerable.Range(0, all.Count).First(i => all[i].Value == Options[o.Key]); typed.Visibility = Visibility.Collapsed; });
            default:
                var text = new TextBox { MaxLength = 400 }; text.TextChanged += delegate { Take(o, text.Text); }; if (o.Kind == OptionKind.Text) return (text, text, () => text.Text = Options[o.Key]);
                return (text, With(text, Browse($"Choose: {o.Name}", () => { if ((o.Kind == OptionKind.File ? AskForProgram(o.Key == VideoOptions.HlaeFile ? "HLAE.exe" : "ffmpeg.exe") : AskForFolder(o.Name, text.Text, o.Key)) is string chosen) text.Text = chosen; })), () => text.Text = Options[o.Key]);
        }
    }

    // ---------- the dialogs of Windows ----------

    string? AskForProgram(string name) { var d = new Microsoft.Win32.OpenFileDialog { Filter = $"{name}|{name}|Programs (*.exe)|*.exe" }; return d.ShowDialog(window) == true ? d.FileName : null; }

    string? AskForFolder(string title, string now, string key)
    {
        try { return FolderDialog.Ask(window, title, now); } catch (System.Runtime.InteropServices.COMException e) { RowOf(key).Tell($"Windows could not show its folder dialog: {e.Message.TrimEnd('.')}. Type the folder instead"); return null; }
    }

    void AskForFolder() { if (AskForFolder("Where should the videos be saved?", FolderBox.Text, Folder) is string chosen) FolderBox.Text = chosen; }

    void AskForConfig()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose a cfg file", Filter = "CS2 cfg file (*.cfg)|*.cfg|All files (*.*)|*.*" }; string? place = null; try { place = Path.IsPathRooted(Clean(ConfigBox.Text)) ? Path.GetDirectoryName(Clean(ConfigBox.Text)) : null; } catch (ArgumentException) { } // something that is no path
        if ((place != null && Directory.Exists(place) ? place : DemoVideo.ConfigFolder(model.Root)) is string start) d.InitialDirectory = start; if (d.ShowDialog(window) == true) ConfigBox.Text = DemoVideo.ConfigName(model.Root, d.FileName);
    }

    // ---------- players ----------

    /// <summary>The players of the demo that is chosen now.</summary>
    public void ShowPlayers(IReadOnlyList<PlayerLook> all) { if (ReferenceEquals(all, players) && groups.Count > 0 && In(PlayerGroup).Box.Children.Count > 0) return; players = all; MakePlayers(); Find(); ShowStates(); }

    void MakePlayers()
    {
        StackPanel box = In(PlayerGroup).Box; People.Clear(); box.Children.Clear(); foreach (string key in Boxes.Keys.Where(k => k.StartsWith("player ", StringComparison.Ordinal)).ToList()) Boxes.Remove(key);
        box.Children.Add(Note(players.Count == 0 ? "Choose a demo first. Then you can rename its players here, hide or highlight their kills, and mute them." : "For this demo only. A player can have another name in the video, and their kills can be hidden or highlighted.", new Thickness(0, 0, 0, 12))); bool before = filling; filling = true; foreach (PlayerLook p in players) { SettingRow r = PlayerRow(p); r.Stack(narrow); r.Show(); box.Children.Add(r); } filling = before;
    }

    SettingRow PlayerRow(PlayerLook p)
    {
        string key = $"player {p.SteamId}"; CheckBox Tick(string text, bool on) { var c = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 5, 18, 5), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(c, $"{text}: {p.Original}"); return c; }
        var name = new TextBox { Text = p.Shown, MaxLength = 40, Width = narrow ? 330 : 200, Margin = new Thickness(0, 0, 20, 0) }; AutomationProperties.SetName(name, $"Name of {p.Original}"); Help.SetTopic(name, "Record.Players"); CheckBox kills = Tick("Kills", p.Kills), highlight = Tick("Highlight", p.Highlight), voice = Tick("Voice", p.Voice); var all = new WrapPanel(); foreach (UIElement e in new UIElement[] { name, kills, highlight, voice }) all.Children.Add(e); People.Add((p, name, kills, highlight, voice));
        PlayerLook Now() => players.First(x => x.SteamId == p.SteamId);
        void Take() { if (filling) return; string text = name.Text.Trim(); players = players.Select(x => x.SteamId != p.SteamId ? x : x with { Name = text == p.Original ? "" : text, Kills = kills.IsChecked == true, Highlight = highlight.IsChecked == true, Voice = voice.IsChecked == true }).ToList(); Told(key); }
        name.TextChanged += delegate { Take(); }; foreach (CheckBox c in new[] { kills, highlight, voice }) { c.Checked += delegate { Take(); }; c.Unchecked += delegate { Take(); }; }
        void Usable() { name.IsEnabled = kills.IsEnabled = highlight.IsEnabled = Maker == VideoRecorder.Hlae; voice.IsEnabled = basics.Voices.IsChecked == true; }
        return Known(new SettingRow(key, p.Original, "Record.Players", name, all, true, "player name voice kills highlight")
        {
            Show = () => { PlayerLook n = Now(); (name.Text, kills.IsChecked, highlight.IsChecked, voice.IsChecked) = (n.Shown, n.Kills, n.Highlight, n.Voice); Usable(); }, IsChanged = () => Now().Changed, PutBack = () => Back(key, () => players = players.Select(x => x.SteamId == p.SteamId ? new PlayerLook(p.SteamId, p.Original) : x).ToList()),
            Idle = () => Maker != VideoRecorder.Hlae && basics.Voices.IsChecked != true ? "Names and kills need HLAE, and voices need Player voices." : null, Say = changed => (changed ? "Changed." : "As in the demo.") + (Maker != VideoRecorder.Hlae ? " Names and kills need HLAE." : basics.Voices.IsChecked != true ? " The voice needs Player voices." : "")
        });
    }

    // ---------- presets ----------

    /// <summary>The rows with the presets. They are made again when a preset or what is set has changed.</summary>
    void ShowPresets()
    {
        StackPanel box = In(PresetGroup).Box; Json.Map now = Choices; IReadOnlyList<VideoPreset> all = model.Settings.Presets.All; List<SettingRow> old = box.Children.OfType<SettingRow>().Where(r => r.Key != "presets").ToList(); ShowSaving();
        if (!old.Select(r => r.Title).SequenceEqual(all.Select(p => p.Name))) { foreach (SettingRow r in old) box.Children.Remove(r); for (int i = 0; i < all.Count; i++) { SettingRow r = PresetRow(all[i].Name); r.Stack(narrow); box.Children.Insert(i, r); } Find(); } foreach (SettingRow r in box.Children.OfType<SettingRow>()) r.Tell(null);
    }

    SettingRow PresetRow(string name)
    {
        VideoPreset? Mine() => model.Settings.Presets.All.FirstOrDefault(p => p.Name == name); Button Do(string text, Action act) { var b = new Button { Content = text, Height = 32, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 8, 0) }; AutomationProperties.SetName(b, $"{text}: {name}"); b.Click += delegate { act(); }; return b; }
        Button use = Do("Use", () => { if (Mine() is VideoPreset p) Use(p); }), rename = Do("Rename", () => new NameDialog(window, "Rename the preset", "Its settings stay.", name, to => Rename(name, to)).ShowDialog()), delete = Do("Delete", () => { if (Ask($"Delete the preset \"{name}\"?", "Your settings of now do not change.", "Delete")) Delete(name); }); delete.Margin = default;
        var three = new StackPanel { Orientation = Orientation.Horizontal }; foreach (Button b in new[] { use, rename, delete }) three.Children.Add(b); return new SettingRow($"preset {name}", name, null, use, three, words: "preset") { Say = _ => Mine() is VideoPreset p ? p.Is(Whole) ? $"In use now. {About(p)}" : About(p) : "" };
    }

    string About(VideoPreset p) => $"{p.Setup.Text("Width")} x {p.Setup.Text("Height")}, {p.Setup.Number("Fps") ?? 60} FPS, {Options.Like(p.Setup.Child("Options")).Summary}";

    void ShowSaving() { string name = PresetName.Text.Trim(); SavePreset.IsEnabled = name.Length > 0; SavePreset.Content = model.Settings.Presets.Has(name) ? "Replace" : "Save"; }

    void Save() { Finish(); if (Wrong is { } bad) { RowOf("presets").Tell($"Something is wrong first: {bad.Text}"); return; } if (model.Settings.Presets.Save(PresetName.Text, Whole) is string wrong) { RowOf("presets").Tell(wrong); return; } model.SaveSettings(); PresetName.Text = ""; Told(); }

    /// <summary>Uses a preset. Settings that are saved nowhere would be lost, so that is asked first.</summary>
    internal void Use(VideoPreset p)
    {
        Finish(); Json.Map now = Whole; if (!p.Is(now) && Rows.Any(r => r.Key != Folder && !r.Key.StartsWith("player ", StringComparison.Ordinal) && r.IsChanged()) && !model.Settings.Presets.All.Any(x => x.Is(now)) && !Ask($"Use \"{p.Name}\"?", "Your settings of now are in no preset. They are replaced.", "Use it")) return; Load(p.Over(now));
    }

    internal string? Rename(string old, string name) { if (model.Settings.Presets.Rename(old, name) is string wrong) return wrong; model.SaveSettings(); Told(); return null; }
    void Delete(string name) { model.Settings.Presets.Delete(name); model.SaveSettings(); Told(); PresetName.Focus(); }

    // ---------- finding ----------

    bool inHelp; // the words are in no name, but in what the question marks say

    /// <summary>Only shows what has all words of the search in its name, its group or its choices. The help is so long that it has most words somewhere, so it only counts when nothing else is found.</summary>
    void Find()
    {
        string[] words = Search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool Has(string text) => words.All(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0); inHelp = !groups.Any(g => g.Rows.Any(r => Has($"{g.Name} {r.Names}")));
        foreach (Group g in groups)
        {
            foreach (SettingRow r in g.Rows) r.Visibility = Has($"{g.Name} {(inHelp ? r.Words : r.Names)}") ? Visibility.Visible : Visibility.Collapsed;
            bool any = words.Length == 0 || g.Rows.Any(r => r.Visibility == Visibility.Visible); g.Head.Visibility = g.Box.Visibility = any ? Visibility.Visible : Visibility.Collapsed; foreach (TextBlock note in g.Box.Children.OfType<TextBlock>()) note.Visibility = words.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Group? first = groups.FirstOrDefault(g => g.Shown); foreach (Group g in groups) g.Head.Margin = new Thickness(0, g == first ? 0 : 34, 0, 10);
        ListGroups(); ShowOverall(); if (words.Length > 0) Scroll.ScrollToTop();
    }

    void ListGroups()
    {
        List<string> names = groups.Where(g => g.Shown).Select(g => g.Name).ToList(); if (names.SequenceEqual(Groups.Items.Cast<string>())) return; following = true; foreach (ItemsControl list in new ItemsControl[] { Groups, Jump }) { list.Items.Clear(); foreach (string n in names) list.Items.Add(n); } Groups.SelectedIndex = Jump.SelectedIndex = names.Count > 0 ? 0 : -1; following = false;
    }

    void ShowOverall()
    {
        if (model == null) return; MarkGroups(); string[] bad = Rows.Where(IsWrong).Select(r => r.Title).ToArray(); if (bad.Length > 0) Overall.Foreground = Look.Brush("Alert"); else Overall.ClearValue(TextBlock.ForegroundProperty); List.IsEnabled = Free; int changed = Rows.Count(r => r.IsChanged()), found = Rows.Count(r => r.Visibility == Visibility.Visible); ResetAll.IsEnabled = Free && changed + wrong.Count > 0;
        Look.Tell(Overall, !Free ? "Locked while a demo is recorded or watched." : Search.Text.Trim().Length > 0 ? found == 0 ? "No setting has these words." : inHelp ? $"No name has these words, but the help of {found} {(found == 1 ? "setting" : "settings")}." : $"{found} {(found == 1 ? "setting" : "settings")} found." : bad.Length > 0 ? $"{(bad.Length == 1 ? "1 setting is" : $"{bad.Length} settings are")} wrong: {string.Join(", ", bad)}." : changed == 0 ? "Nothing is changed. A change counts at once." : $"{changed} {(changed == 1 ? "setting is" : "settings are")} changed. The rest is standard, or as in CS Demo Manager.");
    }

    bool IsWrong(SettingRow r) => (wrong.ContainsKey(r.Key) || Options.Unfit?.Key == r.Key) && r.Idle() == null;

    /// <summary>A group with a wrong value has the color of a problem in both lists, because the row itself can be far away.</summary>
    void MarkGroups()
    {
        foreach (ItemsControl list in new ItemsControl[] { Groups, Jump }) foreach (string name in list.Items.Cast<string>()) if (list.ItemContainerGenerator.ContainerFromItem(name) is Control item)
        {
            bool bad = groups.First(g => g.Name == name).Rows.Any(IsWrong); if (bad) item.Foreground = Look.Brush("Alert"); else item.ClearValue(ForegroundProperty); AutomationProperties.SetItemStatus(item, bad ? "Something is wrong here" : "");
        }
    }

    // ---------- moving ----------

    double TopOf(UIElement e) => e.TranslatePoint(new Point(0, 0), List).Y;
    void GoTo(string group) => Scroll.ScrollToVerticalOffset(TopOf(In(group).Head));

    /// <summary>The list at the left shows in which group the view is.</summary>
    void Follow()
    {
        if (Groups.IsKeyboardFocusWithin || Jump.IsKeyboardFocusWithin) return; Group? at = groups.LastOrDefault(g => g.Shown && TopOf(g.Head) <= Scroll.VerticalOffset + 40); if (at == null || !Groups.Items.Contains(at.Name)) return; following = true; Groups.SelectedItem = Jump.SelectedItem = at.Name; following = false;
    }

    /// <summary>So the last group can stand at the top too.</summary>
    void LeaveRoom()
    {
        if (groups.LastOrDefault(g => g.Shown) is not Group last) return; double needed = Math.Max(18, Scroll.ActualHeight - (List.ActualHeight - TopOf(last.Head))); if (Math.Abs(List.Margin.Bottom - needed) > 1) List.Margin = new Thickness(0, 0, 18, needed);
    }

    /// <summary>With less room the groups are a small list beside the search, and everything stands under its name.</summary>
    void Fit(bool small)
    {
        narrow = small; Groups.Visibility = small ? Visibility.Collapsed : Visibility.Visible; Jump.Visibility = small ? Visibility.Visible : Visibility.Collapsed; foreach (SettingRow r in Rows) r.Stack(small); foreach (var p in People) p.Name.Width = small ? 330 : 200; // then the ticks are together in a line below it
    }

    /// <summary>Goes to a setting, or to the search when none is named.</summary>
    public void Open(string? key)
    {
        if (key == null) { Search.Focus(); return; } Search.Text = ""; UpdateLayout(); SettingRow row = RowOf(key); Scroll.ScrollToVerticalOffset(Math.Max(0, TopOf(row) - 60)); row.Box.Focus();
    }
}
