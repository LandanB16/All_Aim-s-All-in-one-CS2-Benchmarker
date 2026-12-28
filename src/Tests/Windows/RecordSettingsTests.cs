using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Cs2Benchmark.App.Pages;
using Cs2Benchmark.App.Parts;
using Cs2Benchmark.App.Shell;
using Cs2Benchmark.App.Theme;
using Cs2Benchmark.Core;
using Cs2Benchmark.Engine;

namespace Cs2Benchmark.Tests.Windows;

/// <summary>The view "Video settings" of the Demos page: every setting of a recording in one list, without another window.</summary>
[Collection("Windows")]
public sealed class RecordSettingsTests : IDisposable
{
    readonly StandIns pc = new(); readonly string root, demo, pictures;

    public RecordSettingsTests()
    {
        root = pc.Folder["samples"]; pictures = Environment.GetEnvironmentVariable("CS2BENCH_PICTURES") ?? pc.Folder["pictures"]; Directory.CreateDirectory(root); string demos = pc.Folder["matches"]; Directory.CreateDirectory(demos); demo = Path.Combine(demos, "premier-mirage.dem");
        Directory.CreateDirectory(pc.Folder["config"]); File.WriteAllText(pc.Folder[@"config\loginusers.vdf"], "\"users\" { \"76561190000000001\" { \"AccountName\" \"a\" \"MostRecent\" \"1\" \"Timestamp\" \"5\" } }"); string cfg = Path.Combine(pc.At.Csgo, "cfg"); Directory.CreateDirectory(cfg); foreach (string n in new[] { "autoexec.cfg", "practice.cfg" }) File.WriteAllText(Path.Combine(cfg, n), "");
        File.WriteAllText(pc.At.DemoManagerSettings, """{"video":{"hlae":{"parameters":"-novid"}}}"""); File.WriteAllText(demo, "x"); File.Copy(DemoTests.RealMatch, Path.ChangeExtension(demo, ".json")); Environment.SetEnvironmentVariable("CS2BENCH_STANDIN", pc.Folder.Path); Installation.InTests = pc.At;
    }

    public void Dispose() { Installation.InTests = null; pc.Dispose(); }

    static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static async Task Until(Func<bool> done, string what) { for (int i = 0; i < 200; i++) { if (done()) return; await Task.Delay(50); } Assert.Fail($"Waited too long: {what}"); }
    static IEnumerable<T> Below<T>(DependencyObject of) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++) { DependencyObject c = VisualTreeHelper.GetChild(of, i); if (c is T t) yield return t; foreach (T deeper in Below<T>(c)) yield return deeper; } }

    /// <summary>Opens the view with a demo that was read.</summary>
    async Task<(MainWindow, RecordPage, RecordSettings)> Open(double width = 1320, double height = 880, bool read = true)
    {
        MainWindow w = WindowHost.Open(root, width, height); w.OpenRecord(); await Task.Delay(200); var r = (RecordPage)w.Page; if (read) { r.Picker.File = demo; await Until(() => r.Picker.Match != null, "the demo to be read"); } r.View.SelectedIndex = 1; await Task.Delay(300); return (w, r, r.Settings);
    }

    void On(Func<MainWindow, RecordPage, RecordSettings, Task> test, double width = 1320, double height = 880) => WindowHost.Run(async () => { (MainWindow w, RecordPage r, RecordSettings s) = await Open(width, height); await test(w, r, s); await WindowHost.Shut(w); });

    /// <summary>Another value than the one of now that is possible, put in as a user would.</summary>
    static void SetAnother(RecordSettings s, VideoOption o)
    {
        switch (s.Boxes[o.Key])
        {
            case CheckBox tick: tick.IsChecked = tick.IsChecked != true; break;
            case ComboBox choice: choice.SelectedIndex = choice.SelectedIndex == 0 ? 1 : 0; break;
            case TextBox text: text.Text = o.Kind switch { OptionKind.Number => $"{(o.Min >= 1 ? o.Min + 7 : 7)}", OptionKind.Text => "-one", OptionKind.Folder => Path.GetTempPath(), _ => typeof(RecordSettings).Assembly.Location }; break;
        }
    }

    [Fact]
    public void Every_setting_can_be_set_and_put_back_without_another_window() => On((w, r, s) =>
    {
        int windows = Application.Current.Windows.Count;
        foreach (VideoOption o in VideoOptions.All)
        {
            // it can only be set when it does something, so what it needs is chosen first
            s.PutAllBack(); if (o.Key == VideoOptions.RoundsPerPiece) s.RecorderBox.SelectedIndex = 1; if (o.Key == VideoOptions.Bitrate) ((ComboBox)s.Boxes[VideoOptions.Rate]).SelectedIndex = 1;
            Control box = s.Boxes[o.Key]; SettingRow row = s.RowOf(o.Key); Assert.True(box.IsVisible && box.IsEnabled, o.Key); Assert.Equal(o.Name, AutomationProperties.GetName(box)); Assert.Contains(Below<Button>(row), b => Equals(b.Tag, o.Key) && Equals(b.Content, "?")); Assert.Equal(s.Options.IsOfManager(o.Key) ? "As in CS Demo Manager" : "Standard", row.State);
            string before = s.Options[o.Key]; SetAnother(s, o); Assert.Null(s.Wrong); Assert.NotEqual(before, s.Options[o.Key]); Assert.StartsWith("Changed.", row.State); Assert.True(s.Choices.Child("Options")!.Has(o.Key), o.Key); row.ClickPutBack(); Assert.Equal(before, s.Options[o.Key]); Assert.False(s.Choices.Child("Options")!.Has(o.Key));
        }
        // everything that was on the page in earlier versions
        s.PutAllBack(); var fields = new (string Key, string Topic, Action Set, Func<Json.Map, bool> Kept)[]
        {
            (RecordSettings.Size, "Record.Size", () => { ((TextBox)s.Boxes[RecordSettings.Size]).Text = "2560"; ((TextBox)s.Boxes["height"]).Text = "1440"; }, m => m.Text("Width") == "2560" && m.Text("Height") == "1440"), (RecordSettings.Rate, "Record.Size", () => s.RateBox.Text = "144", m => m.Number("Fps") == 144),
            (RecordSettings.Sound, "Record.Sound", () => ((CheckBox)s.Boxes[RecordSettings.Sound]).IsChecked = false, m => m.Flag("Sound") == false), (RecordSettings.Voices, "Record.Voices", () => ((CheckBox)s.Boxes[RecordSettings.Voices]).IsChecked = true, m => m.Flag("Voices") == true), (RecordSettings.XRay, "Record.XRay", () => ((CheckBox)s.Boxes[RecordSettings.XRay]).IsChecked = true, m => m.Flag("XRay") == true), (RecordSettings.KillFeed, "Record.KillFeed", () => ((CheckBox)s.Boxes[RecordSettings.KillFeed]).IsChecked = true, m => m.Flag("OnlyKillFeed") == true),
            (RecordSettings.Config, "Record.Config", () => s.ConfigBox.Text = "practice.cfg", m => m.Text("ConfigFile") == "practice.cfg"), (RecordSettings.Commands, "Record.Commands", () => s.CommandsBox.Text = "cl_drawhud 0", m => m.Text("Commands") == "cl_drawhud 0"), (RecordSettings.Recorder, "Record.Recorder", () => s.RecorderBox.SelectedIndex = 1, m => m.Text("Recorder") == "Game"), (RecordSettings.Folder, "Record.Folder", () => s.FolderBox.Text = @"C:\clips", m => m.Text("Folder") == @"C:\clips"), (RecordSettings.FileName, "Record.FileName", () => s.NameBox.Text = "{map}", m => m.Text("FileName") == "{map}")
        };
        foreach (var f in fields) { SettingRow row = s.RowOf(f.Key); Assert.True(row.Box.IsVisible, f.Key); Assert.Contains(Below<Button>(row), b => Equals(b.Tag, f.Topic)); Assert.False(f.Kept(s.Choices)); f.Set(); Assert.True(f.Kept(s.Choices), f.Key); Assert.StartsWith("Changed.", row.State); }
        Assert.Equal(("2560", "1440", "144 FPS", false, true, true, true), (r.Wide.Text, r.High.Text, r.Fps.SelectedItem, r.Sound.IsChecked == true, r.Voices.IsChecked == true, r.XRay.IsChecked == true, r.KillFeed.IsChecked == true)); // the left side says the same
        r.Fps.SelectedIndex = 0; r.XRay.IsChecked = false; r.Wide.Text = "1920"; Assert.Equal(("30", false, "1920"), (s.RateBox.Text, ((CheckBox)s.Boxes[RecordSettings.XRay]).IsChecked == true, ((TextBox)s.Boxes[RecordSettings.Size]).Text)); r.XRay.IsChecked = true;
        foreach (var f in fields) { s.RowOf(f.Key).ClickPutBack(); Assert.False(f.Kept(s.Choices)); } Assert.EndsWith("saved in " + string.Join("\\", DemoVideo.UsualFolder.Split('\\').Reverse().Take(2).Reverse()) + ".", r.OptionsNote.Text); Assert.Equal("Nothing is changed. A change counts at once.", s.Overall.Text);
        Assert.Equal(windows, Application.Current.Windows.Count); return Task.CompletedTask;
    });

    [Fact]
    public void A_wrong_value_is_not_taken_and_the_way_to_it_is_shown()
    {
      On(async (w, r, s) =>
      {
        TextBox quality = (TextBox)s.Boxes[VideoOptions.Quality]; SettingRow row = s.RowOf(VideoOptions.Quality); quality.Text = "99"; const string Says = "Quality: enter a number from 0 to 51"; Assert.Equal((Says, true, false, Says + "."), (r.Problem.Text, r.ToSetting.IsVisible, r.Start.IsEnabled, row.State)); Assert.Equal("23", s.Options[VideoOptions.Quality]);
        await Task.Delay(100); Assert.Equal(("1 setting is wrong: Quality.", Look.Brush("Alert")), (s.Overall.Text, s.Overall.Foreground)); Brush Of(string group) => ((ListBoxItem)s.Groups.ItemContainerGenerator.ContainerFromItem(group)).Foreground; Assert.Equal((Look.Brush("Alert"), false), (Of("Video file"), Of("Sound") == Look.Brush("Alert"))); s.Open(VideoOptions.Quality); await Task.Delay(100); Save(w, "settings-wrong"); s.RateBox.Text = "24"; Assert.Equal(("99", false), (quality.Text, r.Start.IsEnabled)); // another change does not hide it
        r.View.SelectedIndex = 0; await Task.Delay(100); Click(r.ToSetting); await Task.Delay(200); Assert.Equal(1, r.View.SelectedIndex); double y = row.TranslatePoint(new Point(0, 0), s.Scroll).Y; Assert.InRange(y, 0, s.Scroll.ActualHeight - row.ActualHeight);
        ((ComboBox)s.Boxes[VideoOptions.Rate]).SelectedItem = "Bitrate"; Assert.Equal((true, "Does nothing now. The size follows the bitrate."), (r.Start.IsEnabled, row.State)); ((ComboBox)s.Boxes[VideoOptions.Rate]).SelectedItem = "Quality"; Assert.False(r.Start.IsEnabled); row.ClickPutBack(); Assert.Equal(("23", true, "", false), (quality.Text, r.Start.IsEnabled, r.Problem.Text, r.ToSetting.IsVisible));
        foreach ((string key, TextBox box, string bad, string says) in new[] { (RecordSettings.Rate, s.RateBox, "0", "from 1 to 1000"), (RecordSettings.Folder, s.FolderBox, "videos", "Choose a folder"), (RecordSettings.FileName, s.NameBox, "a/b", "does not allow /"), (RecordSettings.Config, s.ConfigBox, "gone.cfg", "is not in the cfg folder"), (RecordSettings.Size, r.Wide, "1281", "even numbers"), (RecordSettings.Size, r.High, "", "Size: enter the width and the height"), (VideoOptions.FfmpegFile, (TextBox)s.Boxes[VideoOptions.FfmpegFile], @"C:\gone.exe", "was not found"), (VideoOptions.Extra, (TextBox)s.Boxes[VideoOptions.Extra], "-vf \"a\"", "not possible") })
        {
            box.Text = bad; Assert.Contains(says, r.Problem.Text); Assert.Equal((key, false), (s.Wrong!.Value.Key, r.Start.IsEnabled)); Json.Map kept = s.Choices; Assert.DoesNotContain(kept.Keys.Where(k => k is "Folder" or "FileName" or "Fps"), k => bad.Length > 0 && Equals(kept[k], bad)); s.RowOf(key).ClickPutBack(); Assert.Null(s.Wrong); Assert.True(r.Start.IsEnabled, key);
        }
        ((ComboBox)s.Boxes[VideoOptions.Codec]).SelectedItem = "ProRes (for editing)"; Assert.Equal((VideoOptions.Container, false), (s.Wrong!.Value.Key, r.Start.IsEnabled)); Assert.StartsWith("MP4 files cannot hold ProRes (for editing).", s.RowOf(VideoOptions.Container).State);
        // a number that was right for the codec from before
        s.PutAllBack(); ComboBox codec = (ComboBox)s.Boxes[VideoOptions.Codec]; quality.Text = "60"; Assert.False(r.Start.IsEnabled); codec.SelectedItem = "AV1"; Assert.Equal(("60", null), (s.Options[VideoOptions.Quality], s.Wrong?.Text)); codec.SelectedItem = "H.264 on NVIDIA"; Assert.Equal((VideoOptions.Quality, Says), s.Wrong); Assert.Equal(Says + ".", row.State); Assert.False(r.Start.IsEnabled);
        // a wrong value is not what is there at the next start
        s.PutAllBack(); s.NameBox.Text = "good"; s.NameBox.Text = "bad?";
      });
      On((w, r, s) => { Assert.Equal(("good", null), (s.NameBox.Text, s.Wrong?.Text)); return Task.CompletedTask; });
    }

    [Fact]
    public void What_does_nothing_is_gray_and_says_why() => On(async (w, r, s) =>
    {
        SettingRow pieces = s.RowOf(VideoOptions.RoundsPerPiece), feed = s.RowOf(VideoOptions.NoticeSeconds), star = s.RowOf($"player {s.People[0].Player.SteamId}"); Assert.Equal((false, "Does nothing now. Only when CS2 itself records."), (pieces.Box.IsEnabled, pieces.State)); Assert.Contains("needs Player voices", star.State); Assert.False(s.People[0].Voice.IsEnabled); Assert.True(s.People[0].Name.IsEnabled);
        s.RecorderBox.SelectedIndex = 1; Assert.Equal((true, "Standard", false, "Does nothing now. Only HLAE can do this."), (pieces.Box.IsEnabled, pieces.State, feed.Box.IsEnabled, feed.State)); Assert.Equal("Does nothing now. Names and kills need HLAE, and voices need Player voices.", star.State); Assert.All(Below<Button>(feed), b => Assert.True(b.IsEnabled)); /* its question mark can still be asked */ r.Voices.IsChecked = true; Assert.True(s.People[0].Voice.IsEnabled); Assert.False(s.People[0].Name.IsEnabled);
        ((ComboBox)s.Boxes[VideoOptions.Output]).SelectedIndex = 2; Assert.Equal("Does nothing now. Only pictures are saved, and no video.", s.RowOf(VideoOptions.Codec).State); await Task.Delay(100); s.Open(VideoOptions.Container); await Task.Delay(200); Save(w, "settings-gray");
    });

    /// <summary>A codec that is not in the list can be typed as FFmpeg calls it.</summary>
    [Fact]
    public void Something_else_can_be_typed() => On((w, r, s) =>
    {
        var codec = (ComboBox)s.Boxes[VideoOptions.Codec]; var typed = (TextBox)s.Boxes[VideoOptions.Codec + " typed"]; Assert.False(typed.IsVisible); codec.SelectedItem = "Something else ..."; Assert.True(typed.IsVisible); Assert.Equal("libx264", typed.Text); typed.Text = "h264 x"; Assert.Contains("only letters", r.Problem.Text); typed.Text = "h264_vulkan"; Assert.Equal("libx264", s.Options[VideoOptions.Codec]); /* it can still go on */ s.Finish(); Assert.Equal(("h264_vulkan", true), (s.Options[VideoOptions.Codec], r.Start.IsEnabled));
        s.RateBox.Text = "50"; Assert.Equal("h264_vulkan", codec.SelectedItem); s.RowOf(VideoOptions.Codec).ClickPutBack(); Assert.Equal("H.264", codec.SelectedItem);
        // the way to a name of the same family leads over names of none
        var speed = (ComboBox)s.Boxes[VideoOptions.Preset]; speed.SelectedItem = "slow"; codec.SelectedItem = "Something else ..."; foreach (string part in new[] { "libx264r", "libx264rg", "libx264rgb" }) typed.Text = part; s.RateBox.Text = "60"; Assert.Equal(("libx264rgb", "slow"), (s.Options[VideoOptions.Codec], s.Options[VideoOptions.Preset]));
        foreach (string key in new[] { VideoOptions.Codec, VideoOptions.AudioCodec }) { var name = (TextBox)s.Boxes[key + " typed"]; ((ComboBox)s.Boxes[key]).SelectedItem = "Something else ..."; name.Text = ""; Assert.Equal((key, false), (s.Wrong!.Value.Key, r.Start.IsEnabled)); Assert.EndsWith("enter the name that FFmpeg uses", r.Problem.Text); s.RowOf(key).ClickPutBack(); Assert.True(r.Start.IsEnabled); } return Task.CompletedTask;
    });

    /// <summary>What is changed is in an export at once and in the file a moment later, not only when a video starts or the window closes.</summary>
    [Fact]
    public void A_change_is_saved_at_once() => On(async (w, r, s) =>
    {
        Assert.Null(w.Model.Settings.Recording); ((TextBox)s.Boxes[VideoOptions.Quality]).Text = "19"; Assert.Equal("19", ((Json.Map)Json.Parse(SettingsFile.Export(w.Model.Settings))!).Child("Recording")!.Child("Options")!.Text(VideoOptions.Quality)); await Until(() => AppSettings.Load(root, out _).Recording?.Child("Options")?.Text(VideoOptions.Quality) == "19", "the file");
        s.PutAllBack(); Assert.Null(w.Model.Settings.Recording); /* as if nothing was touched, so the size follows CS2 again */ await Until(() => AppSettings.Load(root, out _).Recording == null, "the file");
    });

    /// <summary>Choosing the demo again, or a restart, does not lose the names and hidden kills.</summary>
    [Fact]
    public void The_players_of_a_demo_are_there_again()
    {
        string other = Path.Combine(Path.GetDirectoryName(demo)!, "other.dem"); File.WriteAllText(other, "y"); File.Copy(DemoTests.RealMatch, Path.ChangeExtension(other, ".json"));
        On(async (w, r, s) =>
        {
            s.People[0].Name.Text = "Star"; s.People[1].Kills.IsChecked = false; async Task Read(string file) { r.Picker.File = file; Assert.Null(r.Picker.Match); await Until(() => r.Picker.Match != null, file); }
            await Read(other); Assert.NotEqual("Star", s.People[0].Name.Text); Assert.DoesNotContain(s.Players, p => p.Changed); await Read(demo); Assert.Equal(("Star", false, 2), (s.People[0].Name.Text, s.People[1].Kills.IsChecked == true, s.Players.Count(p => p.Changed)));
        });
        On((w, r, s) => { Assert.Equal(("Star", false), (s.People[0].Name.Text, s.People[1].Kills.IsChecked == true)); s.RowOf($"player {s.People[0].Player.SteamId}").ClickPutBack(); Assert.Equal(1, s.Players.Count(p => p.Changed)); return Task.CompletedTask; });
    }

    /// <summary>The reason is needed while it is being corrected.</summary>
    [Fact]
    public void Why_a_video_failed_stays_while_the_settings_are_corrected() => On(async (w, r, s) =>
    {
        s.FolderBox.Text = pc.Folder["videos"]; pc.Folder.Write("behavior.txt", "no film"); Click(r.Start); await r.Recording; Assert.Equal("The video could not be made", r.Status.Text); string why = r.Hint.Text; r.View.SelectedIndex = 1; ((TextBox)s.Boxes[VideoOptions.Extra]).Text = "-an"; await Task.Delay(100);
        Assert.Equal(("The video could not be made", why, true, true), (r.Status.Text, r.Hint.Text, r.Retry.IsVisible, r.Status.IsVisible)); Assert.True(r.LogRow.Height.Value > 0); Assert.Contains("1 setting", s.Overall.Text.Replace("2 settings", "1 setting")); Save(w, "settings-after-a-failure");
        pc.Folder.Write("behavior.txt", ""); Click(r.Start); await r.Recording; Assert.Equal("Your video is ready", r.Status.Text); r.XRay.IsChecked = true; Assert.Equal("Watch or record a demo", r.Status.Text); Assert.False(r.Retry.IsVisible);
    });

    /// <summary>A demo can be watched with a wrong setting. Only the recording refuses it, and what was marked is never lost.</summary>
    [Fact]
    public void Marked_parts_are_not_lost() => On(async (w, r, s) =>
    {
        w.Model.Settings.Watching = new() { Overlay = false, Warn = false }; string videos = pc.Folder["videos"]; s.FolderBox.Text = videos; TextBox quality = (TextBox)s.Boxes[VideoOptions.Quality]; quality.Text = "99"; Click(r.Watch); await Until(() => r.Beside?.Mark.IsEnabled == true, "the demo with a wrong setting"); Click(r.Beside!.Whole); Click(r.Beside.Make); await r.Recording; Assert.Equal(("Quality: enter a number from 0 to 51", true, true), (r.Problem.Text, r.ToSetting.IsVisible, r.Marked.IsVisible)); Assert.Empty(Directory.Exists(videos) ? Directory.GetFiles(videos) : Array.Empty<string>()); quality.Text = "20"; w.Model.Settings.Marked.Set(r.Picker.File, Array.Empty<DemoClip>());
        // something that is only found when the recording is to begin
        Click(r.Watch); await Until(() => r.Beside?.Mark.IsEnabled == true, "the demo"); Click(r.Beside!.Whole); string state = pc.At.DemoManagerBackup; Directory.CreateDirectory(Path.GetDirectoryName(state)!); File.WriteAllText(state, "{}"); Click(r.Beside.Make); await r.Recording; Assert.Contains("still have to be put back", r.Problem.Text); Assert.Equal((true, "Record the marked part"), (r.Marked.IsVisible, r.Marked.Content)); r.View.SelectedIndex = 0; await Task.Delay(100); Save(w, "marked-is-kept");
        File.Delete(state); quality.Text = "99"; Assert.False(r.Marked.IsEnabled); quality.Text = "21"; Assert.True(r.Marked.IsEnabled); Click(r.Marked); await r.Recording; Assert.True(r.Status.Text == "Your video is ready", r.Problem.Text + r.Log.Text); Assert.Contains("clips", Path.GetFileName((string)r.Hint.ToolTip)); Assert.False(r.Marked.IsVisible);
    });

    /// <summary>What CS Demo Manager can choose besides the kills: deaths, single rounds, and the view of the enemy.</summary>
    [Fact]
    public void Deaths_single_rounds_and_the_view_of_the_enemy_can_be_chosen() => On(async (w, r, s) =>
    {
        DemoPicker p = r.Picker; r.View.SelectedIndex = 0; Assert.False(p.Only.IsVisible); void Part(string text) => p.Parts.SelectedItem = p.Parts.Items.Cast<DemoPicker.PartItem>().Single(x => x.Text == text); Part("All rounds until this player dies"); await Task.Delay(100); Assert.Equal((true, false), (p.Only.IsVisible, p.SeenFrom.IsVisible)); Part("All kills of this player"); await Task.Delay(100); Assert.True(p.SeenFrom.IsVisible); Assert.Contains(Below<Button>(p), b => Equals(b.Tag, "Demo.Rounds") && b.IsVisible);
        p.Only.Text = "3, 99"; Assert.Equal(("This demo has no round 99.", false, "Correct the rounds first."), (p.OnlyNote.Text, r.Start.IsEnabled, r.Estimate.Text)); await Task.Delay(100); Save(w, "part-wrong-round"); p.Only.Text = ""; Assert.False(p.OnlyNote.IsVisible); int[] with = p.Match!.Rounds.Where(x => x.Deaths.ContainsKey(p.Player)).Select(x => x.Number).ToArray(); Part("All deaths of this player"); p.Only.Text = $"{with[0]}, {with[1]}"; p.SeenFrom.SelectedIndex = 1; await Task.Delay(200); Save(w, "part-deaths");
        s.FolderBox.Text = pc.Folder["videos"]; Click(r.Start); await r.Recording; Assert.True(r.Status.Text == "Your video is ready", r.Problem.Text + r.Log.Text); Assert.Contains("deaths", Path.GetFileName((string)r.Hint.ToolTip)); Json.Map[] parts = ((Json.Map)Json.Parse(File.ReadAllText(pc.Folder["video.json"]))!).Items("sequences").Maps.ToArray(); Assert.Equal(2, parts.Length);
        Assert.Equal(with.Take(2).Select(n => p.Match.Rounds.Single(x => x.Number == n)).Select(x => x.Kills.Select((k, i) => (k.Killer, x.VictimOf(i))).First(k => k.Item2 == p.Player).Killer), parts.Select(x => x.Items("playerCameras").Maps.Single().Text("playerSteamId")));
    });

    [Fact]
    public void Presets_are_saved_used_renamed_and_deleted_on_the_page() => On(async (w, r, s) =>
    {
        var asked = new List<string>(); bool yes = true; s.Ask = (head, text, _) => { asked.Add(head); return yes; }; void SaveAs(string name) { s.PresetName.Text = name; Click(s.SavePreset); } Button Do(string what, string name) => Below<Button>(s.RowOf($"preset {name}")).Single(b => Equals(b.Content, what)); IReadOnlyList<VideoPreset> Saved() => AppSettings.Load(root, out _).Presets.All;
        Assert.False(s.SavePreset.IsEnabled); r.Wide.Text = "3840"; r.High.Text = "2160"; ((TextBox)s.Boxes[VideoOptions.Quality]).Text = "16"; s.FolderBox.Text = @"D:\montages"; SaveAs("Montage 4K"); Assert.Equal(("Montage 4K", ""), (Saved().Single().Name, s.PresetName.Text)); Assert.StartsWith("In use now. 3840 x 2160, 60 FPS, MP4, H.264, quality 16", s.RowOf("preset Montage 4K").State); Assert.StartsWith("Montage 4K: MP4", r.OptionsNote.Text);
        s.PutAllBack(); s.FolderBox.Text = @"D:\clips"; ((TextBox)s.Boxes[VideoOptions.Quality]).Text = "28"; s.RateBox.Text = "30"; SaveAs("Discord"); await Task.Delay(200); Save(w, "settings-presets"); Assert.DoesNotContain("In use", s.RowOf("preset Montage 4K").State);
        Click(Do("Use", "Montage 4K")); Assert.Empty(asked); /* the ones from before are a preset too */ Assert.Equal(("3840", "16", 60, @"D:\clips"), (r.Wide.Text, s.Options[VideoOptions.Quality], s.FrameRate, s.SaveIn)); // the folder stays
        s.CommandsBox.Text = "cl_drawhud 0"; yes = false; Click(Do("Use", "Discord")); Assert.Equal("cl_drawhud 0", s.CommandsBox.Text); Assert.Equal("Use \"Discord\"?", asked.Single()); yes = true; Click(Do("Use", "Discord")); Assert.Equal(("", "28"), (s.CommandsBox.Text, s.Options[VideoOptions.Quality]));
        s.PresetName.Text = "discord"; Assert.Equal("Replace", s.SavePreset.Content); s.PresetName.Text = ""; Assert.Contains("already", s.Rename("Discord", "montage 4k")); Assert.Null(s.Rename("Discord", "For friends")); Assert.Equal(new[] { "For friends", "Montage 4K" }, Saved().Select(p => p.Name)); Assert.True(s.RowOf("preset For friends").IsVisible);
        yes = false; Click(Do("Delete", "Montage 4K")); Assert.Equal(2, Saved().Count); yes = true; Click(Do("Delete", "Montage 4K")); Assert.Equal("For friends", Saved().Single().Name); Assert.DoesNotContain(Below<SettingRow>(s), x => x.Title == "Montage 4K");
        s.NameBox.Text = "a?"; SaveAs("wrong"); Assert.Single(Saved()); Assert.Contains("Something is wrong first", s.RowOf("presets").State); s.RowOf(RecordSettings.FileName).ClickPutBack();
        // all at once, after a question
        yes = false; int changes = s.Options.Changes; Click(s.ResetAll); Assert.Equal(changes, s.Options.Changes); yes = true; Click(s.ResetAll); Assert.Equal((0, "Put all video settings back?", 60), (s.Options.Changes, asked.Last(), s.FrameRate)); Assert.False(s.ResetAll.IsEnabled); Assert.Single(Saved());
    });

    [Fact]
    public void The_file_is_named_as_the_user_wants() => On(async (w, r, s) =>
    {
        string videos = pc.Folder["videos"], round = $"round {r.Picker.Chosen!.Round.Number}"; Directory.CreateDirectory(videos); File.WriteAllText(Path.Combine(videos, $"Mirage Player 1 {round}.mp4"), "mine"); s.FolderBox.Text = videos; SettingRow row = s.RowOf(RecordSettings.FileName); Assert.StartsWith("Automatic", row.State);
        foreach (string sign in new[] { "{map}", "{player}", "{round}" }) { Click(Below<Button>(row).Single(b => Equals(b.Content, sign))); s.NameBox.SelectedText = sign == "{round}" ? "" : " "; s.NameBox.SelectionStart = s.NameBox.Text.Length; s.NameBox.SelectionLength = 0; } Assert.Equal("{map} {player} {round}", s.NameBox.Text); Assert.Equal($"Changed. The next video: Mirage Player 1 {round}", row.State);
        r.Picker.Parts.SelectedIndex = 1; Assert.EndsWith("Mirage Player 1 kills", row.State); r.Picker.Parts.SelectedIndex = 0; Assert.EndsWith(round, row.State); s.Open(RecordSettings.FileName); await Task.Delay(200); Save(w, "settings-place");
        Click(r.Start); await r.Recording; Assert.True(r.Status.Text == "Your video is ready", r.Log.Text); Assert.Equal(Path.Combine(videos, $"Mirage Player 1 {round} (2).mp4"), (string)r.Hint.ToolTip); Assert.Equal("mine", File.ReadAllText(Path.Combine(videos, $"Mirage Player 1 {round}.mp4"))); Assert.Equal("{map} {player} {round}", AppSettings.Load(root, out _).Recording!.Text("FileName"));
        Assert.Equal(0, r.View.SelectedIndex); r.View.SelectedIndex = 1; await Task.Delay(200); Assert.True(r.Play.IsVisible); Save(w, "settings-after-a-video"); // the result can still be seen
    });

    [Fact]
    public void Settings_of_an_earlier_version_are_shown_as_they_were() => WindowHost.Run(async () =>
    {
        File.WriteAllText(Path.Combine(root, AppSettings.FileName), """{"AnimatedSky":false,"Recording":{"Width":"2560","Height":"1440","Fps":144,"Sound":false,"Voices":true,"XRay":true,"OnlyKillFeed":true,"ConfigFile":"practice.cfg","Commands":"cl_drawhud 0","Folder":"D:\\clips","Recorder":"Game","Unknown":1,"Options":{"constantRateFactor":"19","roundsPerPiece":"2","recordingOutput":"nonsense"}}}""");
        (MainWindow w, RecordPage r, RecordSettings s) = await Open(); Assert.Equal(("2560", "1440", "144 FPS", false, true, true, true), (r.Wide.Text, r.High.Text, r.Fps.SelectedItem, r.Sound.IsChecked == true, r.Voices.IsChecked == true, r.XRay.IsChecked == true, r.KillFeed.IsChecked == true));
        Assert.Equal(("practice.cfg", "cl_drawhud 0", @"D:\clips", VideoRecorder.Game, "", "19", "2", "video"), (s.ConfigBox.Text, s.CommandsBox.Text, s.SaveIn, s.Maker, s.NamePattern, s.Options[VideoOptions.Quality], s.Options[VideoOptions.RoundsPerPiece], s.Options[VideoOptions.Output])); Assert.Null(s.Wrong); Assert.Empty(w.Model.Settings.Presets.All); await WindowHost.Shut(w);
    });

    [Fact]
    public void A_setting_is_found_by_its_name_or_help() => On(async (w, r, s) =>
    {
        string[] Seen() => Below<SettingRow>(s).Where(x => x.IsVisible).Select(x => x.Title).ToArray(); int all = Seen().Length; Assert.True(all > VideoOptions.All.Count + 11); s.Search.Text = "x-ray"; await Task.Delay(100); Assert.Equal(new[] { "X-ray" }, Seen()); Assert.Equal(("1 setting found.", "What is seen"), (s.Overall.Text, string.Join(",", s.Groups.Items.Cast<string>())));
        s.Search.Text = "smooth gradients"; Assert.Equal(new[] { "Colors" }, Seen()); s.Search.Text = "nvidia"; Assert.Contains("Video codec", Seen()); s.Search.Text = "file video"; Assert.Equal("Size", Seen()[0]); Assert.DoesNotContain("Console commands, one per line", Seen()); s.Search.Text = "quality"; await Task.Delay(100); Assert.Contains("Quality", Seen()); Assert.DoesNotContain("Sound codec", Seen()); Save(w, "settings-search"); s.Search.Text = "smooth gradients"; Assert.Equal("No name has these words, but the help of 1 setting.", s.Overall.Text); s.Search.Text = "xyz123"; await Task.Delay(100); Assert.Empty(Seen()); Assert.Equal("No setting has these words.", s.Overall.Text); s.Search.Text = ""; await Task.Delay(100); Assert.Equal(all, Seen().Length); Assert.Equal(11, s.Groups.Items.Count);
        // the list of groups jumps, and follows
        s.Groups.SelectedItem = "Players"; await Task.Delay(100); TextBlock head = s.List.Children.OfType<TextBlock>().Single(t => t.Text == "Players"); Assert.InRange(head.TranslatePoint(new Point(0, 0), s.Scroll).Y, -1, 40); s.Groups.SelectedItem = "Where it is saved"; await Task.Delay(100); Assert.InRange(s.List.Children.OfType<TextBlock>().Last().TranslatePoint(new Point(0, 0), s.Scroll).Y, -1, 40); s.Scroll.ScrollToTop(); await Task.Delay(100); Assert.Equal("Presets", s.Groups.SelectedItem);
        Assert.Single(Below<TextBlock>(s), t => t.Text.Contains("Fixed cameras"));
        // the wheel over a closed list of choices moves the view, and not the choice
        var codec = (ComboBox)s.Boxes[VideoOptions.Codec]; codec.Focus(); var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent }; double was = s.Scroll.VerticalOffset; codec.RaiseEvent(wheel); await Task.Delay(100); Assert.True(wheel.Handled); Assert.True(s.Scroll.VerticalOffset > was); Assert.Equal("H.264", codec.SelectedItem);
    });

    [Fact]
    public void Nothing_can_be_changed_while_a_video_is_recorded() => On(async (w, r, s) =>
    {
        s.FolderBox.Text = pc.Folder["videos"]; pc.Folder.Write("behavior.txt", "long video"); Click(r.Start); await Until(() => r.Status.Text == "Recording", "CS2"); Assert.Equal(0, r.View.SelectedIndex); r.View.SelectedIndex = 1; await Task.Delay(200);
        Assert.True(r.Status.IsVisible); Assert.Equal("Locked while a demo is recorded or watched.", s.Overall.Text); Assert.All(s.Boxes.Values, b => Assert.False(b.IsEnabled)); Assert.False(s.ResetAll.IsEnabled || s.PresetName.IsEnabled); Assert.True(s.Search.IsEnabled); Save(w, "settings-locked"); await r.Recording; Assert.True(s.FolderBox.IsEnabled); Assert.Equal("1 setting is changed. The rest is standard, or as in CS Demo Manager.", s.Overall.Text);
    });

    /// <summary>In the smallest window, which is also a screen of 1920 x 1080 at 150 %, nothing is cut off and every group can be reached.</summary>
    [Theory]
    [InlineData(1000, 640)]
    [InlineData(1320, 880)]
    public void Everything_fits(double width, double height) => On(async (w, r, s) =>
    {
        string size = $"{width}-"; bool small = w.ActualWidth < 1100; /* a small screen makes the window smaller */ Assert.Equal((!small, small), (s.Groups.IsVisible, s.Jump.IsVisible)); Save(w, size + "settings-1-first");
        foreach ((string group, int n) in s.Groups.Items.Cast<string>().Select((g, i) => (g, i)).Skip(1).ToList()) { if (small) s.Jump.SelectedItem = group; else s.Groups.SelectedItem = group; await Task.Delay(120); Assert.InRange(s.List.Children.OfType<TextBlock>().Single(t => t.Text == group).TranslatePoint(new Point(0, 0), s.Scroll).Y, -1, 40); Save(w, $"{size}settings-{n + 1}-{group.ToLowerInvariant().Replace(' ', '-')}"); }
        double room = s.List.ActualWidth; Assert.All(Below<SettingRow>(s).SelectMany(x => Below<FrameworkElement>(x)).Where(e => e.IsVisible && e is Control or TextBlock), e => { double right = e.TranslatePoint(new Point(e.ActualWidth, 0), s.List).X; Assert.True(right <= room + 1, $"{e} ends at {right} of {room}"); });
        Assert.All(Below<Control>(s).Where(c => c.IsVisible && c.Focusable && c is TextBox or ComboBox or CheckBox), c => Assert.True(AutomationProperties.GetName(c).Length > 0 || c is CheckBox { Content: string }, $"{c}")); // a screen reader has a name for each
        double[] sizes = Below<TextBlock>(s).Where(t => t.IsVisible && t.Text != "?").Select(t => t.FontSize).Distinct().ToArray(); Assert.Subset(new HashSet<double> { 38, 20, 16, 14, 12.5 }, new HashSet<double>(sizes));
        r.View.SelectedIndex = 0; await Task.Delay(300); await WindowHost.TablesFit(w); var chosen = (DataGridRow?)r.Rounds.ItemContainerGenerator.ContainerFromItem(r.Rounds.SelectedItem); Assert.NotNull(chosen); Assert.InRange(chosen.TranslatePoint(new Point(0, 0), r.Rounds).Y, 0, r.Rounds.ActualHeight - 20); Save(w, size + "rounds"); r.OptionsNote.BringIntoView(); r.Change.BringIntoView(); await Task.Delay(200); Save(w, size + "rounds-end");
    }, width, height);

    void Save(MainWindow w, string name) => WindowHost.Picture((FrameworkElement)w.Content, Path.Combine(pictures, name + ".png"));
}
