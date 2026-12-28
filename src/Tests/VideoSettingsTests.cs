using System.IO;
using Cs2Benchmark.Core;

namespace Cs2Benchmark.Tests;

/// <summary>The settings of a video as a whole: what does nothing at the moment, the name of the file, and presets.</summary>
public class VideoSettingsTests
{
    static VideoOptions With(params (string Key, string Value)[] set) { var o = new VideoOptions(); foreach ((string key, string value) in set) Assert.Null(o.Set(key, value)); return o; }

    /// <summary>A gray setting without a reason is a riddle. So there is a reason exactly when it does nothing.</summary>
    [Fact]
    public void Every_setting_that_does_nothing_says_why()
    {
        var all = new[] { With(), With((VideoOptions.Output, "images")), With((VideoOptions.Encoder, "VirtualDub")), With((VideoOptions.Codec, "prores_ks")), With((VideoOptions.Codec, "ffv1")), With((VideoOptions.Codec, "libsvtav1")), With((VideoOptions.Codec, "my_codec")), With((VideoOptions.Rate, "bitrate")) };
        foreach (VideoOptions o in all) foreach (VideoRecorder with in new[] { VideoRecorder.Hlae, VideoRecorder.Game }) foreach (VideoOption one in VideoOptions.All)
        {
            string? why = o.Idle(one.Key, with); Assert.True(o.Counts(one.Key, with) == (why == null), $"{one.Key}: {why}"); if (why != null) { Assert.EndsWith(".", why); Assert.InRange(why.Length, 15, 90); }
        }
        Assert.Equal("Only HLAE can do this.", With().Idle(VideoOptions.NoticeSeconds, VideoRecorder.Game)); Assert.Equal("Only when CS2 itself records.", With().Idle(VideoOptions.RoundsPerPiece, VideoRecorder.Hlae)); Assert.Equal("The size follows the quality.", With().Idle(VideoOptions.Bitrate, VideoRecorder.Hlae)); Assert.Equal("The size follows the bitrate.", all[7].Idle(VideoOptions.Quality, VideoRecorder.Hlae));
        Assert.Equal("Only pictures are saved, and no video.", all[1].Idle(VideoOptions.Codec, VideoRecorder.Hlae)); Assert.Equal("VirtualDub does not pack the video.", all[2].Idle(VideoOptions.Codec, VideoRecorder.Hlae)); Assert.Equal("ProRes (for editing) does not have this.", all[3].Idle(VideoOptions.Quality, VideoRecorder.Hlae));
    }

    [Fact]
    public void One_setting_can_be_put_back_alone()
    {
        VideoOptions o = With((VideoOptions.Codec, "hevc_nvenc"), (VideoOptions.Preset, "p7"), (VideoOptions.Quality, "19")); Assert.Equal("23", o.Standard(VideoOptions.Quality)); o.Reset(VideoOptions.Quality); Assert.Equal(("23", 2), (o[VideoOptions.Quality], o.Changes));
        o.Reset(VideoOptions.Codec); Assert.Equal(("libx264", "", 0), (o[VideoOptions.Codec], o[VideoOptions.Preset], o.Changes)); // H.264 does not know p7
    }

    /// <summary>What the user reads as the value from before. Some standards are those of CS Demo Manager, and some always were those of this app.</summary>
    [Fact]
    public void The_value_from_before_is_said_in_words()
    {
        var o = new VideoOptions((Json.Map)Json.Parse("""{"video":{"trueView":true,"ffmpegSettings":{"videoContainer":"mkv","constantRateFactor":18}}}""")!);
        Assert.Equal(("MKV", "18", "on", "nothing", "3 seconds", "16:9, stretched"), (o.StandardText(VideoOptions.Container), o.StandardText(VideoOptions.Quality), o.StandardText(VideoOptions.TrueView), o.StandardText(VideoOptions.HlaeFile), o.StandardText(VideoOptions.Lead), o.StandardText(VideoOptions.Shape)));
        Assert.True(o.IsOfManager(VideoOptions.Container)); Assert.True(o.IsOfManager(VideoOptions.HlaeFolder)); Assert.False(o.IsOfManager(VideoOptions.Shape)); Assert.False(o.IsOfManager(VideoOptions.Lead)); Assert.All(VideoOptions.All, one => Assert.NotEqual("", o.StandardText(one.Key)));
    }

    /// <summary>Who never changed CS Demo Manager has AVI with MP3 there, and this app makes MP4 with AAC of it. That must not be called the same.</summary>
    [Theory]
    [InlineData("""{"video":{"ffmpegSettings":{"videoContainer":"avi","videoCodec":"libx264","audioCodec":"libmp3lame"}}}""", false, false, "MP4", "AAC")]
    [InlineData("""{"video":{}}""", false, false, "MP4", "AAC")]
    [InlineData("""{"video":{"ffmpegSettings":{"videoContainer":"avi","videoCodec":"libx264","audioCodec":"flac"}}}""", false, true, "MP4", "FLAC (without loss)")]
    [InlineData("""{"video":{"ffmpegSettings":{"videoContainer":"mp4","videoCodec":"libx264","audioCodec":"libmp3lame"}}}""", true, true, "MP4", "MP3")]
    public void Only_what_CS_Demo_Manager_really_has_is_called_so(string file, bool type, bool sound, string typeText, string soundText)
    {
        var o = new VideoOptions(Map(file)); Assert.Equal((type, sound, typeText, soundText), (o.IsOfManager(VideoOptions.Container), o.IsOfManager(VideoOptions.AudioCodec), o.StandardText(VideoOptions.Container), o.StandardText(VideoOptions.AudioCodec))); Assert.True(o.IsOfManager(VideoOptions.Codec)); Assert.Contains("AVI and MP3", VideoOptions.Of(VideoOptions.Container).Help);
    }

    /// <summary>CS Demo Manager adds "playback.launchParameters" to the command of CS2 with both recorders, and "video.hlae.parameters" to that of HLAE.exe.</summary>
    [Fact]
    public void Start_options_go_to_CS2_and_the_ones_of_HLAE_to_HLAE()
    {
        Json.Map manager = Map("""{"playback":{"launchParameters":"-high","width":1280},"video":{"hlae":{"parameters":"-debug"}}}"""); var o = new VideoOptions(manager); Assert.Equal(("-high", "-debug", true), (o[VideoOptions.Launch], o[VideoOptions.HlaeParameters], o.IsOfManager(VideoOptions.Launch))); Assert.Null(o.ManagerSettings());
        Assert.Null(o.Set(VideoOptions.Launch, "-threads 8")); Json.Map told = o.ManagerSettings()!; Assert.Equal(("-threads 8", 1280.0, "-debug"), (told.Child("playback")!.Text("launchParameters"), told.Child("playback")!.Number("width"), told.Child("video")!.Child("hlae")!.Text("parameters"))); Assert.Equal("-high", manager.Child("playback")!.Text("launchParameters"));
        VideoOptions old = VideoOptions.From(Map("""{"hlaeParameters":"-one"}"""), null); Assert.Equal(("-one", ""), (old[VideoOptions.HlaeParameters], old[VideoOptions.Launch])); told = old.ManagerSettings()!; Assert.Equal(("-one", false), (told.Child("video")!.Child("hlae")!.Text("parameters"), told.Has("playback")));
        foreach (VideoRecorder with in new[] { VideoRecorder.Hlae, VideoRecorder.Game }) Assert.True(old.Counts(VideoOptions.Launch, with)); Assert.False(old.Counts(VideoOptions.HlaeParameters, VideoRecorder.Game));
    }

    /// <summary>H.264 and H.265 end at 51, also on a graphics card. Only AV1 and VP9 go on to 63.</summary>
    [Theory]
    [InlineData("libx264", 51)]
    [InlineData("hevc_nvenc", 51)]
    [InlineData("h264_amf", 51)]
    [InlineData("libsvtav1", 63)]
    [InlineData("libvpx-vp9", 63)]
    public void The_highest_quality_number_depends_on_the_codec(string codec, int most)
    {
        VideoOptions o = With((VideoOptions.Codec, codec)); Assert.Null(o.Set(VideoOptions.Quality, $"{most}")); Assert.Equal($"Quality: enter a number from 0 to {most}", o.Set(VideoOptions.Quality, $"{most + 1}")); Assert.Null(o.Problem);
        o.Set(VideoOptions.Codec, "libsvtav1"); Assert.Null(o.Set(VideoOptions.Quality, "55")); o.Set(VideoOptions.Codec, codec); Assert.Equal(most == 63 ? null : (VideoOptions.Quality, "Quality: enter a number from 0 to 51"), o.Unfit); Assert.Equal(o.Problem, VideoOptions.From(o.ToJson(), null).Problem); /* it is named at the next start too */ if (most == 51) { o.Set(VideoOptions.Rate, "bitrate"); Assert.Null(o.Problem); }
    }

    /// <summary>The codec was that of CS Demo Manager, and another one was set there since then.</summary>
    [Fact]
    public void A_speed_of_another_codec_is_not_kept()
    {
        Json.Map av1 = Map("""{"video":{"ffmpegSettings":{"videoCodec":"libsvtav1","videoContainer":"mp4"}}}"""), saved = With((VideoOptions.Preset, "slow"), (VideoOptions.Tune, "film")).ToJson(); VideoOptions o = VideoOptions.From(saved, av1); Assert.Equal(("", "", 0), (o[VideoOptions.Preset], o[VideoOptions.Tune], o.Changes)); Assert.DoesNotContain("slow", o.Parameters(60));
        Assert.Equal("slow", VideoOptions.From(saved, null)[VideoOptions.Preset]); Assert.Equal("", With((VideoOptions.Preset, "slow")).With(av1)[VideoOptions.Preset]); Assert.Equal("slow", With((VideoOptions.Preset, "slow")).Copy()[VideoOptions.Preset]);
        Assert.Equal("mine", VideoOptions.From(Map("""{"preset":"mine"}"""), av1)[VideoOptions.Preset]); // no codec has this in its list, so the user has typed it
    }

    [Fact]
    public void A_name_can_be_checked_before_it_is_taken()
    {
        Assert.Null(VideoOptions.Check(VideoOptions.Codec, "libx264r")); Assert.Contains("only letters", VideoOptions.Check(VideoOptions.Codec, "h264 x")); Assert.Contains("enter the name", VideoOptions.Check(VideoOptions.Codec, "")); Assert.Null(VideoOptions.Check(VideoOptions.Tune, ""));
    }

    // ---------- what is recorded ----------

    static readonly DemoMatch Two = new()
    {
        TickRate = 64, LastTick = 60000, Players = new Dictionary<string, string> { ["1"] = "me", ["2"] = "ann", ["3"] = "bob" }, Rounds = new[]
        {
            new MatchRound { Number = 1, From = 6400, To = 12000, Kills = new[] { ("1", 7040.0), ("1", 7200.0), ("3", 9000.0) }, Victims = new[] { "2", "3", "1" }, Deaths = new Dictionary<string, double> { ["2"] = 7040, ["3"] = 7200, ["1"] = 9000 } },
            new MatchRound { Number = 2, From = 20000, To = 23200, Kills = new[] { ("1", 21000.0) }, Victims = new[] { "3" }, Deaths = new Dictionary<string, double> { ["3"] = 21000, ["1"] = 22000 } }, new MatchRound { Number = 3, From = 30000, To = 33200 }
        }
    };

    [Fact]
    public void Deaths_and_only_some_rounds_can_be_recorded()
    {
        Assert.Equal(new[] { (9000 - 320, 9000 + 192), (22000 - 320, 22000 + 192) }, VideoRequest.PartsOf(Two, VideoPart.Deaths, 0, "1")); Assert.Equal(new[] { (22000 - 320, 22000 + 192) }, VideoRequest.PartsOf(Two, VideoPart.Deaths, 0, "1", null, new[] { 2, 3 }));
        Assert.Equal(new[] { (7040 - 320, 7200 + 192) }, VideoRequest.PartsOf(Two, VideoPart.Kills, 0, "1", null, new[] { 1 })); Assert.Equal(new[] { (30000 - 192, 33200 + 192) }, VideoRequest.PartsOf(Two, VideoPart.Lives, 0, "1", null, new[] { 3 })); Assert.Empty(VideoRequest.PartsOf(Two, VideoPart.Kills, 0, "1", null, new[] { 3 }));
    }

    [Theory]
    [InlineData("", null, null)]
    [InlineData(" 3, 7,12-15 ", "3 7 12 13 14 15", null)]
    [InlineData("3 7", "3 7", null)]
    [InlineData("7,", "7", null)]
    [InlineData("two", "", "Write the rounds like this: 3, 7, 12-15")]
    [InlineData("15-12", "", "Write the rounds like this: 3, 7, 12-15")]
    [InlineData("3, 40", "", "This demo has no round 40")]
    public void The_rounds_are_written_as_people_write_them(string text, string? rounds, string? wrong) { var all = VideoRounds.Read(text, Enumerable.Range(1, 24), out string? said); Assert.Equal((rounds, wrong), (all == null ? null : string.Join(" ", all), said)); }

    /// <summary>Through the eyes of who dies. Two kills in one part change the view halfway, as CS Demo Manager does it.</summary>
    [Fact]
    public void A_kill_can_be_seen_from_the_other_side()
    {
        Assert.Equal(new[] { (6720, "2", "ann"), (7120, "3", "bob"), (20680, "3", "bob") }, VideoRequest.OthersOf(Two, VideoPart.Kills, "1")); Assert.Equal(new[] { (8680, "3", "bob"), (21680, "1", "me") }, VideoRequest.OthersOf(Two, VideoPart.Deaths, "1")); /* nobody has killed me there */ Assert.Empty(VideoRequest.OthersOf(Two, VideoPart.Lives, "1"));
        var r = new VideoRequest { Player = "1", PlayerName = "me", Views = new[] { 7000 }, Parts = VideoRequest.PartsOf(Two, VideoPart.Kills, 0, "1"), Others = VideoRequest.OthersOf(Two, VideoPart.Kills, "1") };
        string Seen(VideoRequest v) => string.Join(" | ", Map(v.ToConfig("x")).Items("sequences").Maps.Select(s => string.Join(" ", s.Items("playerCameras").Maps.Select(c => $"{c.Number("tick")}:{c.Text("playerName")}")))); Assert.Equal("6720:ann 7120:bob | 20680:bob", Seen(r)); Assert.Equal("6720:me 7000:me | 20680:me", Seen(r with { Others = Array.Empty<(int, string, string)>() }));
        Assert.Equal("7150:bob", Seen(r with { Parts = new[] { (7150, 7300) } })); // a piece that begins in the middle
        DemoMatch again = DemoMatch.FromJson(Map(Two.ToJson().ToText())); Assert.Equal("bob", VideoRequest.OthersOf(again, VideoPart.Kills, "1")[1].Name); DemoMatch old = Two with { Rounds = Two.Rounds.Select(x => x with { Victims = Array.Empty<string>() }).ToArray() }; Assert.Equal(VideoRequest.OthersOf(Two, VideoPart.Kills, "1"), VideoRequest.OthersOf(old, VideoPart.Kills, "1"));
    }

    [Fact]
    public void Before_and_after_are_two_numbers_and_can_be_nothing()
    {
        VideoOptions o = With((VideoOptions.Lead, "5")); Assert.Equal("5", VideoOptions.From(o.ToJson(), null)[VideoOptions.AfterRound]); /* one number for both, as in older versions */ Assert.Null(o.Set(VideoOptions.AfterRound, "0")); o = VideoOptions.From(o.ToJson(), null); Assert.Equal(new[] { (30000 - 320, 33200) }, VideoRequest.PartsOf(Two, VideoPart.Round, 3, "1", o));
        o = With((VideoOptions.BeforeKill, "0")); Assert.Equal((21000, 21000 + 192), VideoRequest.PartsOf(Two, VideoPart.Kills, 0, "1", o).Last()); o.Set(VideoOptions.AfterKill, "0"); Assert.Equal((21000, 21000 + 64), VideoRequest.PartsOf(Two, VideoPart.Kills, 0, "1", o).Last()); // else there would be nothing to see
        var clips = new DemoClips(Two); clips.Add(Two.Rounds[2], 1, 0); Assert.Equal((30000 - 64, 33200), clips.Parts().Single());
    }

    // ---------- players ----------

    /// <summary>Ten hidden players are not set again because the demo was read once more.</summary>
    [Fact]
    public void The_players_of_the_last_demos_are_remembered()
    {
        var s = new AppSettings(); var players = new Dictionary<string, string> { ["1"] = "me", ["2"] = "ann" }; Assert.Equal(new[] { new PlayerLook("1", "me"), new PlayerLook("2", "ann") }, s.Looks.Of(@"C:\a.dem", players)); PlayerLook[] mine = { new("1", "me") { Name = "Star" }, new("2", "ann") { Kills = false, Voice = false } };
        Assert.False(s.Looks.Keep(@"C:\a.dem", s.Looks.Of(@"C:\a.dem", players))); Assert.True(s.Looks.Keep(@"C:\a.dem", mine)); Assert.False(s.Looks.Keep(@"C:\a.dem", mine)); AppSettings again = AppSettings.Parse(s.ToText()); Assert.Equal(mine, again.Looks.Of(@"c:\A.dem", players)); Assert.DoesNotContain(again.Looks.Of(@"C:\b.dem", players), p => p.Changed);
        Assert.DoesNotContain("Star", SettingsFile.Export(s)); // they belong to demos on this PC
        for (int i = 0; i < PlayerLooks.Most; i++) s.Looks.Keep($"{i}.dem", mine); Assert.DoesNotContain(s.Looks.Of(@"C:\a.dem", players), p => p.Changed); Assert.Equal(PlayerLooks.Most, s.Looks.ToList().Count); Assert.True(s.Looks.Keep("5.dem", players.Select(p => new PlayerLook(p.Key, p.Value)))); Assert.Equal(PlayerLooks.Most - 1, s.Looks.ToList().Count);
    }

    /// <summary>Without a name FFmpeg fails, and only after CS2 has played the whole demo.</summary>
    [Theory]
    [InlineData(VideoOptions.Codec, "Video codec")]
    [InlineData(VideoOptions.AudioCodec, "Sound codec")]
    public void A_codec_needs_a_name(string key, string name)
    {
        VideoOptions o = With((VideoOptions.Preset, "slow")); string before = o[key]; Assert.Equal($"{name}: enter the name that FFmpeg uses", o.Set(key, "  ")); Assert.Equal((before, "slow"), (o[key], o[VideoOptions.Preset])); Assert.Null(o.Set(VideoOptions.Preset, "")); Assert.Null(o.Set(VideoOptions.Pixels, ""));
    }

    /// <summary>CS Demo Manager also uses them with HLAE: when picture and sound are put together, and when the video is made of single pictures.</summary>
    [Fact]
    public void Input_parameters_count_with_both_recorders()
    {
        foreach (VideoRecorder with in new[] { VideoRecorder.Hlae, VideoRecorder.Game }) { Assert.True(With().Counts(VideoOptions.Input, with)); Assert.False(With((VideoOptions.Output, "images")).Counts(VideoOptions.Input, with)); Assert.False(With((VideoOptions.Encoder, "VirtualDub")).Counts(VideoOptions.Input, with)); }
    }

    [Fact]
    public void Rounds_and_pictures_are_whole_numbers()
    {
        VideoOptions o = With((VideoOptions.RoundsPerPiece, "2"), (VideoOptions.BFrames, "3")); Assert.Equal("Restart CS2 after: enter a whole number from 0 to 60", o.Set(VideoOptions.RoundsPerPiece, "0.4")); Assert.Equal("B-frames in a row: enter a whole number from 0 to 16", o.Set(VideoOptions.BFrames, "2,5")); Assert.Equal(("2", "3"), (o[VideoOptions.RoundsPerPiece], o[VideoOptions.BFrames])); Assert.Null(o.Set(VideoOptions.RoundsPerPiece, "0"));
    }

    // ---------- the name of the file ----------

    static readonly VideoName.Facts Known = new() { Map = "Mirage", Player = "Ann", What = "round 9", Demo = "premier-mirage", Width = 1920, Height = 1080, Fps = 60, Now = new DateTime(2026, 12, 28, 21, 5, 9) };

    [Theory]
    [InlineData("", "")] // the name is made by the app
    [InlineData("clip", "clip")]
    [InlineData("{map} {player} {round}", "Mirage Ann round 9")]
    [InlineData("{MAP}_{date}_{time}", "Mirage_2026-12-28_21-05-09")]
    [InlineData("{demo} {size} {fps}", "premier-mirage 1920x1080 60")]
    public void A_video_is_named_as_the_user_wants(string pattern, string name) { Assert.Null(VideoName.Problem(pattern)); Assert.Equal(name, VideoName.Of(pattern, Known)); }

    [Theory]
    [InlineData("a/b", "/")]
    [InlineData("a: b", ":")]
    [InlineData("why?", "?")]
    [InlineData("a\tb", "not possible")]
    [InlineData("{map", "{")]
    [InlineData("{mapp}", "{mapp}")]
    [InlineData("clip.", "end with a dot")]
    [InlineData("con", "Windows")]
    [InlineData("LPT1.a", "Windows")]
    public void A_name_that_Windows_does_not_allow_is_refused(string pattern, string says) => Assert.Contains(says, VideoName.Problem(pattern));

    [Fact]
    public void A_name_is_never_too_long_or_empty()
    {
        Assert.Contains("100", VideoName.Problem(new string('a', 101))); Assert.InRange(VideoName.Of("{player}{player}", Known with { Player = new string('b', 90) }).Length, 1, 120);
        Assert.Equal("x AC_DC ok", VideoName.Of("x {player}", Known with { Player = "A<C_D>C? ok" })); // the name of a player can have any sign
        Assert.Equal("", VideoName.Of("{player}", Known with { Player = "???" })); Assert.Equal("_nul", VideoName.Of("{player}", Known with { Player = "nul" })); Assert.Equal("Ann", VideoName.Of("{player}", Known with { Player = "Ann.. " }));
        Assert.All(VideoName.Parts, p => Assert.NotEqual(p.Sign, VideoName.Of(p.Sign, Known)));
    }

    // ---------- presets ----------

    static Json.Map Map(string text) => (Json.Map)Json.Parse(text)!;

    [Fact]
    public void Presets_are_saved_used_renamed_and_deleted()
    {
        var all = new VideoPresets(); Json.Map now = Map("""{"Width":"3840","Height":"2160","Fps":60,"Folder":"D:\\clips","Options":{"constantRateFactor":"16"}}"""); Assert.Null(all.Save(" Montage 4K ", now)); Assert.Null(all.Save("Discord", Map("""{"Width":"1280","Folder":"D:\\clips"}""")));
        Assert.Equal(new[] { "Discord", "Montage 4K" }, all.All.Select(p => p.Name)); VideoPreset big = all.All[1]; Assert.False(big.Setup.Has("Folder")); Assert.True(now.Has("Folder")); // the folder belongs to this PC
        Assert.True(big.Is(now)); Assert.True(big.Is(Map(now.ToText().Replace("clips", "other")))); Assert.False(big.Is(Map("""{"Width":"1280"}""")));
        Json.Map used = all.All[0].Over(now); Assert.Equal(("1280", @"D:\clips", 60.0), (used.Text("Width"), used.Text("Folder"), used.Number("Fps"))); /* what is not in it stays */ used["Width"] = "1"; Assert.Equal("1280", all.All[0].Setup.Text("Width"));
        Assert.Null(all.Save("DISCORD", now)); Assert.Equal(("DISCORD", 2), (all.All[0].Name, all.All.Count)); Assert.True(all.All[0].Is(now)); // saving again replaces it
        Assert.Contains("name", all.Save("  ", now)); Assert.Contains("40", all.Save(new string('a', 41), now)); Assert.Contains("already", all.Rename("DISCORD", "montage 4k")); Assert.Null(all.Rename("DISCORD", "Discord")); Assert.Null(all.Rename("Discord", "For friends")); Assert.Equal(new[] { "For friends", "Montage 4K" }, all.All.Select(p => p.Name));
        all.Delete("For friends"); Assert.Single(all.All);
    }

    /// <summary>"Discord" is saved with H.264 as it is in CS Demo Manager, and later there is AV1.</summary>
    [Fact]
    public void A_preset_makes_the_same_video_when_CS_Demo_Manager_is_changed()
    {
        Json.Map Now(VideoOptions o) => new() { ["Width"] = "1280", ["Options"] = o.Values() }; VideoOptions before = With((VideoOptions.Preset, "slow"), (VideoOptions.FfmpegFile, @"C:\mine\ffmpeg.exe")); var all = new VideoPresets(); all.Save("Discord", Now(before)); VideoPreset p = all.All[0]; Assert.True(p.Is(Now(before))); Assert.DoesNotContain("mine", p.Setup.ToText()); // a path belongs to this PC
        var after = new VideoOptions(Map("""{"video":{"ffmpegSettings":{"videoCodec":"libsvtav1","videoContainer":"mkv","audioCodec":"libopus","constantRateFactor":30}}}""")); Assert.Null(after.Set(VideoOptions.FfmpegFile, @"D:\other.exe")); Assert.False(p.Is(Now(after)));
        VideoOptions used = after.Like(p.Over(Now(after)).Child("Options")); Assert.Equal(("libx264", "slow", "mp4", "aac", "23", @"D:\other.exe"), (used[VideoOptions.Codec], used[VideoOptions.Preset], used[VideoOptions.Container], used[VideoOptions.AudioCodec], used[VideoOptions.Quality], used[VideoOptions.FfmpegFile])); Assert.True(p.Is(Now(used))); Assert.Equal(before.Parameters(60), used.Parameters(60));
    }

    [Fact]
    public void Presets_are_in_the_settings_file_and_go_to_another_PC()
    {
        var mine = new AppSettings { Recording = Map("""{"Width":"3840","Folder":"D:\\mine","FileName":"{map}"}""") }; mine.Presets.Save("Montage 4K", mine.Recording!); AppSettings again = AppSettings.Parse(mine.ToText()); Assert.True(again.Presets.All.Single().Is(mine.Recording!)); Assert.Equal("{map}", again.Recording!.Text("FileName"));
        string file = SettingsFile.Export(mine); Assert.Contains("Montage 4K", file); Assert.DoesNotContain("mine", file); AppSettings other = SettingsFile.Import(new AppSettings { Recording = Map("""{"Folder":"E:\\theirs"}""") }, file); Assert.Equal("Montage 4K", other.Presets.All.Single().Name); Assert.Equal(@"E:\theirs", other.Recording!.Text("Folder"));
    }

    /// <summary>A file from before there were presets, and one that somebody has edited.</summary>
    [Fact]
    public void Old_and_damaged_settings_files_load_as_before()
    {
        const string old = """{"AnimatedSky":false,"Graphs":{},"Recording":{"Width":"2560","Height":"1440","Fps":120,"Sound":true,"Voices":false,"XRay":false,"OnlyKillFeed":true,"ConfigFile":"practice.cfg","Commands":"cl_drawhud 0","Folder":"D:\\clips","Recorder":"Game","Options":{"constantRateFactor":"19"}}}""";
        AppSettings s = AppSettings.Parse(old); Assert.Empty(s.Presets.All); Assert.Equal(("2560", 120.0, "practice.cfg", @"D:\clips", "Game", "19"), (s.Recording!.Text("Width"), s.Recording.Number("Fps"), s.Recording.Text("ConfigFile"), s.Recording.Text("Folder"), s.Recording.Text("Recorder"), s.Recording.Child("Options")!.Text("constantRateFactor")));
        var with = new AppSettings(); with.Presets.Save("mine", Map("""{"Width":"1"}""")); Assert.Equal("mine", SettingsFile.Import(with, old).Presets.All.Single().Name); // an old file has none, so the own ones stay
        s = AppSettings.Parse("""{"Presets":[{"Name":"a","Setup":{"Width":"1","Folder":"C:\\x"}},{"Name":"A","Setup":{}},{"Name":"","Setup":{}},{"Name":"no setup"},5]}"""); Assert.Equal("a", s.Presets.All.Single().Name); Assert.False(s.Presets.All[0].Setup.Has("Folder"));
    }
}
