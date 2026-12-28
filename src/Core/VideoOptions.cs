using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cs2Benchmark.Core;

public enum OptionKind { Switch, Choice, Number, Text, File, Folder }

/// <summary>One thing that can be set for a recording. The help is what its question mark shows.</summary>
public sealed record VideoOption(string Key, string Group, string Name, OptionKind Kind, string Help)
{
    public double Min { get; init; }
    public double Max { get; init; }
    /// <summary>Behind the box of a number, such as "seconds".</summary>
    public string Unit { get; init; } = "";
    /// <summary>A number can be empty, and a choice can be something that is not in the list.</summary>
    public bool Free { get; init; }
    /// <summary>A number of things, so half of one makes no sense.</summary>
    public bool Whole { get; init; }
}

/// <summary>How one player is shown in a video. Only HLAE can do the first three.</summary>
/// <param name="Original">The name in the demo.</param>
public sealed record PlayerLook(string SteamId, string Original)
{
    /// <summary>Another name for the video, or nothing.</summary>
    public string Name { get; init; } = "";
    public bool Kills { get; init; } = true;
    public bool Highlight { get; init; }
    public bool Voice { get; init; } = true;
    public string Shown => Name.Length > 0 ? Name : Original;
    public bool Changed => Shown != Original || !Kills || Highlight || !Voice;
}

/// <summary>
/// Everything that CS Demo Manager, HLAE and FFmpeg can be told for a recording, besides what the page shows itself. What the user has not changed is as in CS Demo Manager.
/// </summary>
public sealed class VideoOptions
{
    public const string File = "Video file", Sound = "Sound", Made = "What is made", Seen = "What is seen", Length = "How much is recorded", Recorder = "Recorder", Program = "FFmpeg";
    public const string Container = "videoContainer", Shape = "shape", Codec = "videoCodec", Rate = "rate", Quality = "constantRateFactor", Bitrate = "bitrate", Preset = "preset", Tune = "tune", Pixels = "pixelFormat", Keyframes = "keyframes", BFrames = "bFrames",
        AudioCodec = "audioCodec", AudioBitrate = "audioBitrate", Output = "recordingOutput", Encoder = "encoderSoftware", Join = "concatenateSequences", KeepRaw = "keepRawFilesOnGameError", TrueView = "trueView", Assists = "showAssists", NoticeSeconds = "deathNoticesDuration",
        Lead = "lead", AfterRound = "afterRound", BeforeKill = "beforeKill", AfterKill = "afterKill", RoundsPerPiece = "roundsPerPiece", HlaeFile = "hlaeFile", HlaeFolder = "hlaeFolder", HlaeParameters = "hlaeParameters", Launch = "launchParameters", FfmpegFile = "customExecutableLocation", Input = "inputParameters", Extra = "outputParameters";
    const string Stretched = "stretch", Bars = "bars", Recorded = "recorded", Yes = "true", No = "false", ByQuality = "quality", ByBitrate = "bitrate";

    public static readonly IReadOnlyList<VideoOption> All = new VideoOption[]
    {
        new(Container, File, "File type", OptionKind.Choice, "The kind of file. MP4 plays everywhere and every site takes it. MKV takes every codec, and a file that was cut off can still be played. MOV is for video editors, mostly with ProRes. AVI is old and large. CS Demo Manager begins with AVI and MP3 sound. This app makes MP4 with AAC of that, because many programs and sites take nothing else."),
        new(Shape, File, "Shape of the picture", OptionKind.Choice, "Screens and video sites are 16:9. A narrower picture, such as 1280 x 960, is stretched to 16:9 at first, as CS2 looks on your screen with stretched scaling. Or it keeps its shape between black bars, or the file stays as it was recorded. A picture wider than 16:9 gets bars above and below instead of being stretched."),
        new(Codec, File, "Video codec", OptionKind.Choice, "What packs the pictures. H.264 plays everywhere. H.265 and AV1 need about a third less space for the same picture, but older programs cannot open them. The ones with NVIDIA, AMD or Intel in their name run on the graphics card: much faster, and a little larger for the same quality. They only work with such a card.") { Free = true },
        new(Rate, File, "Size follows", OptionKind.Choice, "Quality: every scene looks equally good, and the file gets as large as it needs to be. Bitrate: the file size is known before, but hectic scenes with many smokes can get blurry."),
        new(Quality, File, "Quality", OptionKind.Number, "A lower number looks better and makes a larger file. About 18 looks like the game, 23 is good for sending, above 28 you see blocks. 6 less doubles the file. For AV1 and VP9 the same picture has a higher number: about 30 instead of 23, and they go up to 63. All others end at 51.") { Max = 63, Unit = "lower is better" },
        new(Bitrate, File, "Bitrate", OptionKind.Number, "How many megabits each second of video may have. For 1080p at 60 FPS, YouTube recommends 12, for 1440p 24 and for 2160p 53 to 68.") { Min = 0.5, Max = 800, Unit = "Mbit/s" },
        new(Preset, File, "Speed of the encoder", OptionKind.Choice, "A slower one makes a smaller file of the same quality and takes longer. With HLAE the video is packed while CS2 plays, so a slow one also slows the recording down. The video itself never stutters from it.") { Free = true },
        new(Tune, File, "Tuned for", OptionKind.Choice, "Makes the encoder pay more attention to one kind of picture. Most videos do not need it.") { Free = true },
        new(Pixels, File, "Colors", OptionKind.Choice, "How exactly colors are saved. 4:2:0 with 8 bits plays everywhere. 4:4:4 keeps thin colored lines sharp, such as a crosshair, and 10 bits make smooth gradients of smoke and sky, but many players and sites cannot show them.") { Free = true },
        new(Keyframes, File, "Full picture every", OptionKind.Number, "Only a full picture can be jumped to or cut at. Fewer seconds make cutting easier and the file larger. Empty leaves it to the encoder.") { Min = 0.1, Max = 60, Unit = "seconds", Free = true },
        new(BFrames, File, "B-frames in a row", OptionKind.Number, "Pictures that are worked out from the one before and the one after. More make the file smaller. Some editors work better with 0. Empty leaves it to the encoder.") { Max = 16, Free = true, Whole = true },

        new(AudioCodec, Sound, "Sound codec", OptionKind.Choice, "What packs the sound. AAC plays everywhere. Opus sounds better at the same size. FLAC, ALAC and PCM lose nothing and are larger, which is good for editing.") { Free = true },
        new(AudioBitrate, Sound, "Sound bitrate", OptionKind.Number, "How many kilobits each second of sound may have. 192 is good, above 320 nobody hears a difference. It does nothing for codecs without loss.") { Min = 32, Max = 1000, Unit = "kbit/s" },

        new(Output, Made, "Save", OptionKind.Choice, "A video, every picture as a file of its own, or both. Single pictures are for editing in programs such as After Effects. They need very much space: about 370 MB for each second of 1080p at 60 FPS."),
        new(Encoder, Made, "Made by", OptionKind.Choice, "FFmpeg packs the video as it is set here. VirtualDub makes an AVI file without any packing, which is huge, and none of the settings for the video file count then."),
        new(Join, Made, "One video of all parts", OptionKind.Switch, "On: all kills or rounds are joined to one video. Off: every part stays a video of its own, together in one folder."),
        new(KeepRaw, Made, "Keep the raw files after an error", OptionKind.Switch, "When CS2 crashes in the middle, what it has recorded until then stays in a folder beside the videos. It can be large. After a recording that worked, raw files are always deleted."),

        new(TrueView, Seen, "True view", OptionKind.Switch, "Shows the view exactly as the player had it, with where they really aimed. Without it, CS2 smooths the view between the ticks of the demo."),
        new(Assists, Seen, "Assists in the kill feed", OptionKind.Switch, "Shows who helped, such as \"A + B killed C\". Off shows only who made the kill."),
        new(NoticeSeconds, Seen, "Kills stay in the feed for", OptionKind.Number, "How long a kill can be read at the top right. CS2 itself shows it for about 5 seconds. Only HLAE can change it.") { Min = 1, Max = 60, Unit = "seconds" },

        new(Lead, Length, "Before a round", OptionKind.Number, "How much is recorded before the players can move, also when a whole round is marked while you watch.") { Max = 30, Unit = "seconds" },
        new(AfterRound, Length, "After a round", OptionKind.Number, "How much is recorded after the round is decided, or after the death of the player when only that long is recorded. It is the same as before a round until you change it.") { Max = 30, Unit = "seconds" },
        new(BeforeKill, Length, "Before a kill or death", OptionKind.Number, "How much of the time before each kill or death is in a video of them. Two that are close together are one part.") { Max = 60, Unit = "seconds" },
        new(AfterKill, Length, "After a kill or death", OptionKind.Number, "How much of the time after each kill or death is in a video of them. Before and after together are always at least 1 second.") { Max = 60, Unit = "seconds" },

        new(RoundsPerPiece, Recorder, "Restart CS2 after", OptionKind.Number, "Only when CS2 records itself. It then writes every picture as a file, and a long recording can fill the drive. So CS2 is closed after this many rounds, the video of them is made, the pictures are deleted, and CS2 starts again at the next round. At the end the pieces are joined to one video. 0 records everything at once.") { Max = 60, Unit = "rounds, 0 is never", Whole = true },

        new(HlaeFile, Recorder, "Own HLAE", OptionKind.File, "The HLAE.exe that is used instead of the one that CS Demo Manager has downloaded. It helps when CS2 was updated and only a newer HLAE works. Empty uses that of CS Demo Manager."),
        new(HlaeFolder, Recorder, "Own settings folder for HLAE", OptionKind.Folder, "A folder from which CS2 takes its settings when HLAE starts it. CS2 looks in the folder \"cfg\" in it. Your graphics settings are still put there for the video, and the folder is as before afterwards. Empty uses that of CS Demo Manager."),
        new(Launch, Recorder, "More start options for CS2", OptionKind.Text, "They are added when CS2 starts for the video, with both recorders, such as -high. CS Demo Manager always adds -insecure and -novid itself. A wrong one can keep CS2 from starting."),
        new(HlaeParameters, Recorder, "More options for HLAE", OptionKind.Text, "They go to HLAE.exe itself and not to CS2. Only for those who know HLAE. A wrong one can keep CS2 from starting."),

        new(FfmpegFile, Program, "Own FFmpeg", OptionKind.File, "The ffmpeg.exe that is used instead of the one that CS Demo Manager has downloaded, for example a newer one or one with more codecs. Empty uses that of CS Demo Manager."),
        new(Input, Program, "More input parameters", OptionKind.Text, "They stand before the pictures in the command of FFmpeg. Only for those who know FFmpeg. With HLAE they count when picture and sound are put together, or when the video is made of single pictures."),
        new(Extra, Program, "More output parameters", OptionKind.Text, "They stand at the end of the command of FFmpeg and win over everything above, such as -vf eq=saturation=1.2 or -maxrate 30M -bufsize 60M. A wrong one makes the video fail. Quotation marks are not possible.")
    };
    public static VideoOption Of(string key) => All.First(o => o.Key == key);

    readonly Dictionary<string, string> changed; readonly Json.Map? manager;
    VideoOptions(Dictionary<string, string> changed, Json.Map? manager) { this.changed = changed; this.manager = manager; }
    public VideoOptions(Json.Map? manager = null) : this(new(), manager) { }

    /// <param name="saved">What <see cref="ToJson"/> gave. What is not possible any more is left out.</param>
    /// <param name="manager">The settings file of CS Demo Manager.</param>
    public static VideoOptions From(Json.Map? saved, Json.Map? manager)
    {
        var all = new VideoOptions(manager); if (saved == null) return all; foreach (VideoOption o in All) if (saved.Text(o.Key) is string value) all.Set(o, value, false); // a quality that is too high now stays, so that it is named
        // the codec follows CS Demo Manager and can be another one by now. A speed of the one from before would make the video fail
        if (saved.Text(Codec) == null) foreach (string key in new[] { Preset, Tune }) if (all.IsOfAnother(key)) all.changed.Remove(key);
        return all;
    }

    public Json.Map ToJson() { var m = new Json.Map(); foreach (VideoOption o in All) if (changed.TryGetValue(o.Key, out string? v)) m[o.Key] = v; return m; }
    /// <summary>The value of each option, whether it was changed or not. This is what stays the same when CS Demo Manager is changed.</summary>
    public Json.Map Values() { var m = new Json.Map(); foreach (VideoOption o in All) m[o.Key] = this[o.Key]; return m; }
    public VideoOptions Copy() => With(manager);
    /// <summary>The same choices with other settings of CS Demo Manager.</summary>
    public VideoOptions With(Json.Map? other) { var all = new VideoOptions(new Dictionary<string, string>(changed), other); if (all.Now != Now) { all.changed.Remove(Preset); all.changed.Remove(Tune); } return all; }
    /// <summary>Other saved choices with the same settings of CS Demo Manager.</summary>
    public VideoOptions Like(Json.Map? saved) => From(saved, manager);
    public bool IsChanged(string key) => changed.ContainsKey(key);
    public int Changes => changed.Count;
    public void Reset() => changed.Clear();
    /// <summary>Puts one of them back.</summary>
    public void Reset(string key) { if (key == Codec && FamilyOf(Standard(key)) != Now) { changed.Remove(Preset); changed.Remove(Tune); } changed.Remove(key); }

    public string this[string key] => changed.TryGetValue(key, out string? v) ? v : Standard(key);
    public bool On(string key) => this[key] == Yes;
    public double Number(string key) => Numbers.Read(this[key]) ?? 0;

    /// <summary>Takes a value, or says what is wrong with it. The standard value is not kept, so that it still follows CS Demo Manager.</summary>
    public string? Set(string key, string value)
    {
        return Set(Of(key), value, true);
    }

    /// <summary>What is wrong with a value, without taking it. For a name that is still being typed.</summary>
    public static string? Check(string key, string value) { value = value.Trim(); return Wrong(Of(key), ref value); }

    string? Set(VideoOption o, string value, bool strict)
    {
        string key = o.Key; value = value.Trim(); if (Wrong(o, ref value) is string wrong) return key == Quality ? QualityProblem : wrong; if (strict && key == Quality && Numbers.Read(value) > MostQuality) return QualityProblem;
        if (key == Codec && FamilyOf(value) != Now) { changed.Remove(Preset); changed.Remove(Tune); } // the other codec does not know them
        if (value == Standard(key)) changed.Remove(key); else changed[key] = value; return null;
    }

    static string? Wrong(VideoOption o, ref string value)
    {
        switch (o.Kind)
        {
            case OptionKind.Switch: return value is Yes or No ? null : $"{o.Name} can only be on or off";
            case OptionKind.Number:
                if (value.Length == 0 && o.Free) return null;
                if (Numbers.Read(value.Replace(',', '.')) is not double n || n < o.Min || n > o.Max) return $"{o.Name}: enter a {(o.Whole ? "whole " : "")}number from {Numbers.Write(o.Min)} to {Numbers.Write(o.Max)}"; if (o.Whole && n != Math.Floor(n)) return $"{o.Name}: enter a whole number from {Numbers.Write(o.Min)} to {Numbers.Write(o.Max)}";
                value = Numbers.Write(n); return null;
            case OptionKind.Choice when !o.Free: string v = value; return Fixed(o.Key).Any(c => c.Value == v) ? null : $"{o.Name}: choose one of the list";
            case OptionKind.Choice when value.Length == 0 && o.Key is Codec or AudioCodec: return $"{o.Name}: enter the name that FFmpeg uses"; // nothing is only an answer where the encoder can choose itself
            case OptionKind.Choice: return Regex.IsMatch(value, @"^[\w\-]*\z") ? null : $"{o.Name}: only letters, numbers, - and _ are possible";
            case OptionKind.Text: return value.IndexOfAny(new[] { '"', '\'', '\r', '\n', '{', '}', ';', '|', '&', '<', '>', '^', '%' }) >= 0 ? $"{o.Name}: quotation marks, brackets and the signs ; | & < > ^ % are not possible" : null; // they would end the text in the console of CS2 or in the one of Windows
            default: return value.IndexOf('"') >= 0 ? $"{o.Name}: this is not a path" : null;
        }
    }

    // ---------- what there is to choose ----------

    static readonly (string Value, string Name)[] Speeds = new[] { "ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow" }.Select(s => (s, s)).ToArray();
    static (string, string)[] Steps(int last, string fastAt) => Enumerable.Range(0, last + 1).Select(i => ($"{i}", i == 0 ? fastAt == "high" ? "0 (slowest)" : "0 (fastest)" : i == last ? fastAt == "high" ? $"{i} (fastest)" : $"{i} (slowest)" : $"{i}")).ToArray();

    static (string Value, string Name)[] Fixed(string key) => key switch
    {
        Container => new[] { ("mp4", "MP4"), ("mkv", "MKV"), ("mov", "MOV"), ("avi", "AVI") },
        Codec => new[]
        {
            ("libx264", "H.264"), ("libx265", "H.265"), ("libsvtav1", "AV1"), ("libaom-av1", "AV1 (libaom, very slow)"), ("libvpx-vp9", "VP9"), ("h264_nvenc", "H.264 on NVIDIA"), ("hevc_nvenc", "H.265 on NVIDIA"), ("av1_nvenc", "AV1 on NVIDIA (RTX 40 or newer)"),
            ("h264_amf", "H.264 on AMD"), ("hevc_amf", "H.265 on AMD"), ("av1_amf", "AV1 on AMD (RX 7000 or newer)"), ("h264_qsv", "H.264 on Intel"), ("hevc_qsv", "H.265 on Intel"), ("av1_qsv", "AV1 on Intel (Arc)"), ("prores_ks", "ProRes (for editing)"), ("utvideo", "Ut Video (without loss)"), ("ffv1", "FFV1 (without loss)")
        },
        Shape => new[] { (Stretched, "16:9, stretched"), (Bars, "16:9, with black bars"), (Recorded, "As recorded") },
        Rate => new[] { (ByQuality, "Quality"), (ByBitrate, "Bitrate") },
        Pixels => new[] { ("", "Standard"), ("yuv420p", "4:2:0, 8 bits (plays everywhere)"), ("yuv422p", "4:2:2, 8 bits"), ("yuv444p", "4:4:4, 8 bits"), ("yuv420p10le", "4:2:0, 10 bits"), ("p010le", "4:2:0, 10 bits (graphics cards)"), ("yuv422p10le", "4:2:2, 10 bits"), ("yuv444p10le", "4:4:4, 10 bits") },
        AudioCodec => new[] { ("aac", "AAC"), ("libmp3lame", "MP3"), ("libopus", "Opus"), ("ac3", "AC-3"), ("flac", "FLAC (without loss)"), ("alac", "ALAC (without loss)"), ("pcm_s16le", "PCM (not packed)") },
        Output => new[] { ("video", "A video"), ("images-and-video", "A video and every picture"), ("images", "Only every picture") },
        Encoder => new[] { ("FFmpeg", "FFmpeg"), ("VirtualDub", "VirtualDub (not packed)") },
        _ => Array.Empty<(string, string)>()
    };

    enum Family { X264, X265, Svt, Aom, Vp9, Nvenc, Amf, Qsv, ProRes, Lossless, Other }
    static Family FamilyOf(string codec) => codec switch
    {
        "libx264" or "libx264rgb" => Family.X264, "libx265" => Family.X265, "libsvtav1" => Family.Svt, "libaom-av1" => Family.Aom, "libvpx-vp9" => Family.Vp9, "prores_ks" => Family.ProRes, "utvideo" or "ffv1" or "huffyuv" or "ffvhuff" or "rawvideo" => Family.Lossless,
        _ => codec.EndsWith("_nvenc", StringComparison.Ordinal) ? Family.Nvenc : codec.EndsWith("_amf", StringComparison.Ordinal) ? Family.Amf : codec.EndsWith("_qsv", StringComparison.Ordinal) ? Family.Qsv : Family.Other
    };
    Family Now => FamilyOf(this[Codec]);

    /// <summary>The highest number for the quality. FFmpeg refuses a higher one, and only after CS2 has played the demo. For a codec that is not known here nothing is refused.</summary>
    double MostQuality => Now is Family.Svt or Family.Aom or Family.Vp9 or Family.Other ? 63 : 51;
    string QualityProblem => $"Quality: enter a number from 0 to {MostQuality}";

    static IEnumerable<(string Value, string Name)> SpeedsOf(Family f) => f switch
    {
        Family.X264 or Family.X265 => Speeds, Family.Svt => Steps(13, "high"), Family.Aom => Steps(8, "high"), Family.Vp9 => Steps(5, "high"), Family.Nvenc => new[] { ("p1", "p1 (fastest)"), ("p2", "p2"), ("p3", "p3"), ("p4", "p4"), ("p5", "p5"), ("p6", "p6"), ("p7", "p7 (slowest)") },
        Family.Amf => new[] { ("speed", "speed"), ("balanced", "balanced"), ("quality", "quality") }, Family.Qsv => Speeds.Skip(2), Family.ProRes => new[] { ("0", "Proxy"), ("1", "LT"), ("2", "Standard"), ("3", "HQ"), ("4", "4444"), ("5", "4444 XQ") }, _ => Array.Empty<(string, string)>()
    };
    static IEnumerable<(string Value, string Name)> TunesOf(Family f) => f switch
    {
        Family.X264 => new[] { "film", "animation", "grain", "fastdecode", "zerolatency" }.Select(t => (t, t)), Family.X265 => new[] { "animation", "grain", "fastdecode", "zerolatency" }.Select(t => (t, t)),
        Family.Nvenc => new[] { ("hq", "high quality"), ("ll", "low latency"), ("ull", "very low latency"), ("lossless", "without loss") }, _ => Array.Empty<(string, string)>()
    };

    /// <summary>Whether a speed or tuning is one of another codec. What no codec has in its list was typed by the user and is left alone.</summary>
    bool IsOfAnother(string key)
    {
        bool In(Family f) => (key == Preset ? SpeedsOf(f) : TunesOf(f)).Any(c => c.Value == this[key]); return IsChanged(key) && !In(Now) && Enum.GetValues(typeof(Family)).Cast<Family>().Any(In);
    }

    /// <summary>What can be chosen now. The speeds are other ones for each codec. An empty value leaves it to the encoder.</summary>
    public IReadOnlyList<(string Value, string Name)> Choices(string key)
    {
        IEnumerable<(string Value, string Name)> own = key switch
        {
            Preset => SpeedsOf(Now), Tune => TunesOf(Now), _ => Fixed(key)
        };
        List<(string, string)> all = own.ToList(); if (key is Preset or Tune) all.Insert(0, ("", "Standard"));
        string now = this[key]; if (all.All(c => c.Item1 != now)) all.Add((now, now)); return all; // something of the user
    }

    /// <summary>The standard value: that of CS Demo Manager, except where this app always had its own.</summary>
    public string Standard(string key)
    {
        Json.Map? video = manager?.Child("video"), hlae = video?.Child("hlae"); string Path(Json.Map? m, string on, string path) => m?.Flag(on) == true ? m.Text(path) ?? "" : "";
        switch (key)
        {
            case Shape: return Stretched; case Rate: return ByQuality; case Bitrate: return "20"; case Output: return "video"; case Encoder: return "FFmpeg"; case Join: case Assists: return Yes; case KeepRaw: return No; case NoticeSeconds: case BeforeKill: return "5"; case AfterKill: case Lead: case RoundsPerPiece: return "3"; case AfterRound: return this[Lead]; // it was one number for both in older versions
            case TrueView: return video?.Flag(TrueView) == true ? Yes : No;
            case HlaeFile: return Path(hlae, "customLocationEnabled", "customExecutableLocation"); case HlaeFolder: return Path(hlae, "configFolderEnabled", "configFolderPath"); case HlaeParameters: return hlae?.Text("parameters") ?? ""; case Launch: return manager?.Child("playback")?.Text("launchParameters") ?? "";
            case FfmpegFile: return Path(video?.Child("ffmpegSettings"), "customLocationEnabled", "customExecutableLocation");
            case Container: case Codec: case AudioCodec: case Input: case Extra: return VideoRequest.FileSettingsOf(manager).Text(key) ?? "";
            case Quality: case AudioBitrate: return VideoRequest.FileSettingsOf(manager).Number(key) is double n ? Numbers.Write(n) : "";
            default: return "";
        }
    }

    static readonly string[] OfManager = { TrueView, HlaeFile, HlaeFolder, HlaeParameters, Launch, FfmpegFile, Container, Codec, AudioCodec, Input, Extra, Quality, AudioBitrate };
    /// <summary>Whether the standard value is what is set in CS Demo Manager. Its AVI with MP3 becomes MP4 with AAC here, so these two are not always.</summary>
    public bool IsOfManager(string key)
    {
        if (key is not (Container or AudioCodec)) return OfManager.Contains(key); return Standard(key) == (manager?.Child("video")?.Child("ffmpegSettings")?.Text(key) ?? (key == Container ? "avi" : "libmp3lame"));
    }

    /// <summary>The standard value for people.</summary>
    public string StandardText(string key)
    {
        VideoOption o = Of(key); string value = Standard(key); if (o.Kind == OptionKind.Choice) return Fixed(key).Where(c => c.Value == value).Select(c => c.Name).FirstOrDefault() ?? (value.Length > 0 ? value : "Standard");
        return o.Kind == OptionKind.Switch ? value == Yes ? "on" : "off" : value.Length == 0 ? "nothing" : o.Unit is "" or "lower is better" ? value : $"{value} {o.Unit.Split(',')[0]}";
    }

    // ---------- what fits together ----------

    /// <summary>Whether an option does something with the others as they are.</summary>
    public bool Counts(string key, VideoRecorder recorder)
    {
        bool video = this[Output] != "images", packed = video && this[Encoder] == "FFmpeg", rated = Now is not (Family.ProRes or Family.Lossless);
        return key switch
        {
            Shape or Container or Codec or AudioCodec or AudioBitrate or FfmpegFile or Extra or Input => packed, Encoder or Join => video,
            Rate => packed && rated && Now != Family.Other, Quality => packed && rated && this[Rate] == ByQuality, Bitrate => packed && rated && this[Rate] == ByBitrate, Preset => packed && Choices(Preset).Count > 1, Tune => packed && Choices(Tune).Count > 1, Pixels => packed,
            Keyframes => packed && rated, BFrames => packed && Now is Family.X264 or Family.X265 or Family.Nvenc or Family.Amf or Family.Qsv, NoticeSeconds or HlaeFile or HlaeFolder or HlaeParameters => recorder == VideoRecorder.Hlae, RoundsPerPiece => recorder == VideoRecorder.Game, _ => true
        };
    }

    /// <summary>Why an option does nothing with the others as they are, or null when it does something.</summary>
    public string? Idle(string key, VideoRecorder recorder)
    {
        if (Counts(key, recorder)) return null; if (key is NoticeSeconds or HlaeFile or HlaeFolder or HlaeParameters) return "Only HLAE can do this."; if (key == RoundsPerPiece) return "Only when CS2 itself records.";
        if (this[Output] == "images") return "Only pictures are saved, and no video."; if (this[Encoder] != "FFmpeg") return "VirtualDub does not pack the video.";
        if (key == Quality && Counts(Bitrate, recorder)) return "The size follows the bitrate."; if (key == Bitrate && Counts(Quality, recorder)) return "The size follows the quality.";
        return $"{Choices(Codec).First(c => c.Value == this[Codec]).Name} does not have this.";
    }

    /// <summary>What cannot work together, or null.</summary>
    public string? Problem => Unfit?.Text;

    /// <summary>The same with the option that has to be changed. It was tried with FFmpeg which file takes which codec.</summary>
    public (string Key, string Text)? Unfit
    {
        get
        {
            if (this[Output] == "images" || this[Encoder] != "FFmpeg") return null; if (Counts(Quality, VideoRecorder.Hlae) && Number(Quality) > MostQuality) return (Quality, QualityProblem);
            string type = this[Container], codec = this[Codec], sound = this[AudioCodec]; bool av1 = codec.Contains("av1"), h265 = codec.Contains("265") || codec.Contains("hevc");
            string Name(string key, string value) => Fixed(key).Where(c => c.Value == value).Select(c => c.Name).DefaultIfEmpty(value).First(); string? no = type switch
            {
                "mp4" when Now is Family.ProRes or Family.Lossless => codec, "mov" when av1 || Now == Family.Vp9 => codec, "avi" when h265 => codec, "mov" when sound is "libopus" or "flac" => sound, "avi" when sound is "libopus" or "alac" => sound, _ => null
            };
            return no == null ? null : (Container, $"{Name(Container, type)} files cannot hold {Name(no == codec ? Codec : AudioCodec, no)}. Choose the file type MKV{(no == codec && Now is Family.ProRes or Family.Lossless ? " or MOV" : no == codec && (h265 || av1) || no == sound ? " or MP4" : "")}, or another codec");
        }
    }

    // ---------- the shape of the picture ----------

    /// <summary>How large the finished video is. No line of the recording is lost: a narrow picture gets wider and a wide one gets higher. Both numbers are even, because most codecs need that.</summary>
    public (int Width, int Height) FinalSize(int width, int height)
    {
        double shape = width / (double)Math.Max(1, height); if (width < 1 || height < 1 || this[Shape] == Recorded || !Counts(Shape, VideoRecorder.Hlae) || Math.Abs(shape * 9 / 16 - 1) < 0.01 /* such as 1366 x 768 */) return (width, height);
        return shape < 16 / 9.0 ? (Even(height * 16 / 9.0), Even(height)) : (Even(width), Even(width * 9 / 16.0));
    }
    static int Even(double v) => 2 * (int)Math.Round(v / 2, MidpointRounding.AwayFromZero);

    /// <summary>What FFmpeg does with each picture for that, or nothing. The numbers are worked out here, because brackets have a meaning for HLAE and Windows.</summary>
    string Rescale(int width, int height)
    {
        (int w, int h) = FinalSize(width, height); if ((w, h) == (width, height)) return ""; const string Square = "setsar=1"; bool wide = width / (double)height > 16 / 9.0;
        if (this[Shape] == Stretched && !wide) return $"scale={w}:{h}:flags=lanczos,{Square}";
        (int inW, int inH) = wide ? (w, Math.Min(h, Even(w * (double)height / width))) : (Math.Min(w, Even(h * (double)width / height)), h);
        return $"{((inW, inH) == (width, height) ? "" : $"scale={inW}:{inH}:flags=lanczos,")}pad={w}:{h}:{(w - inW) / 2}:{(h - inH) / 2},{Square}";
    }

    /// <summary>FFmpeg only takes the last "-vf". One of the user's own is done first, and then this.</summary>
    static string WithFilter(string parameters, string filter)
    {
        if (filter.Length == 0 || parameters.Contains("-filter_complex") || parameters.Contains("-lavfi")) return parameters; // these cannot be together with it
        Match own = Regex.Matches(parameters, @"(?<!\S)(?:-vf|-filter:v)\s+(\S+)").Cast<Match>().LastOrDefault(); if (own == null) return $"{parameters} -vf {filter}".Trim();
        return parameters.Insert(own.Index + own.Length, "," + filter);
    }

    // ---------- for CS Demo Manager ----------

    static readonly string[] Packing = { Codec, Rate, Quality, Bitrate, Preset, Tune, Pixels, Keyframes, BFrames, Extra };

    /// <summary>The settings of the video file. CS Demo Manager only knows a quality for H.264 and similar codecs, so the parameters are written here as soon as something of it was changed.</summary>
    /// <param name="width">The size of the recording. Without it the picture is not rescaled.</param>
    public Json.Map FileSettings(int fps, int width = 0, int height = 0)
    {
        Json.Map all = VideoRequest.FileSettingsOf(manager); foreach (string key in new[] { Container, Codec, AudioCodec, Input }) all[key] = this[key];
        all[Quality] = Number(Quality); all[AudioBitrate] = Number(AudioBitrate); string own = this[FfmpegFile]; if (IsChanged(FfmpegFile)) { all["customLocationEnabled"] = own.Length > 0; all["customExecutableLocation"] = own; }
        string filter = Rescale(width, height); if (Packing.Any(IsChanged)) all[Extra] = WithFilter(Parameters(fps), filter);
        else if (filter.Length > 0) all[Extra] = WithFilter(all.Text(Extra) is { Length: > 0 } theirs ? theirs : $"-pix_fmt yuv420p -crf {this[Quality]}", filter); // CS Demo Manager only uses its own two when it is given no others
        return all;
    }

    /// <summary>What FFmpeg is told about packing the pictures.</summary>
    public string Parameters(int fps)
    {
        Family f = Now; var all = new List<string>(); void Add(string name, string value) { if (value.Length > 0) all.Add($"{name} {value}"); }
        bool Knows(string key) => Choices(key).Any(c => c.Value == this[key]) && (IsChanged(key) || this[key].Length > 0);
        if (Knows(Preset)) Add(f switch { Family.Aom or Family.Vp9 => "-cpu-used", Family.Amf => "-quality", Family.ProRes => "-profile:v", _ => "-preset" }, this[Preset]);
        if (Knows(Tune) && f is Family.X264 or Family.X265 or Family.Nvenc) Add("-tune", this[Tune]);
        string q = this[Quality], rate = Numbers.Write(Math.Round(Number(Bitrate) * 1000));
        if (f is not (Family.ProRes or Family.Lossless) && !(f == Family.Nvenc && this[Tune] == "lossless"))
            all.Add(this[Rate] == ByBitrate && f != Family.Other ? $"-b:v {rate}k{(f is Family.Svt or Family.Aom or Family.Vp9 ? "" : $" -maxrate {rate}k -bufsize {Numbers.Write(2 * Math.Round(Number(Bitrate) * 1000))}k")}" : f switch
            {
                Family.Aom or Family.Vp9 => $"-crf {q} -b:v 0", Family.Nvenc => $"-rc vbr -cq {q} -b:v 0", Family.Amf => $"-rc cqp -qp_i {q} -qp_p {q}", Family.Qsv => $"-global_quality {q}", _ => $"-crf {q}"
            });
        if (Counts(Keyframes, VideoRecorder.Hlae) && this[Keyframes].Length > 0) Add("-g", Math.Max(1, Math.Round(Number(Keyframes) * fps)).ToString("0", CultureInfo.InvariantCulture));
        if (Counts(BFrames, VideoRecorder.Hlae)) Add("-bf", this[BFrames]);
        Add("-pix_fmt", this[Pixels].Length > 0 ? this[Pixels] : f == Family.ProRes ? this[Preset] is "4" or "5" ? "yuv444p10le" : "yuv422p10le" : "yuv420p"); if (this[Extra].Length > 0) all.Add(this[Extra]);
        return string.Join(" ", all);
    }

    /// <summary>
    /// Some things can only be told to CS Demo Manager in its own settings. This is its settings file with them, or null when nothing of it was changed.
    /// </summary>
    public Json.Map? ManagerSettings()
    {
        string[] keys = { HlaeFile, HlaeFolder, HlaeParameters, Launch, FfmpegFile }; if (!keys.Any(IsChanged)) return null;
        var all = (Json.Map)Json.Parse((manager ?? new Json.Map()).ToText())!; Json.Map In(Json.Map m, string key) { if (m.Child(key) is Json.Map there) return there; var made = new Json.Map(); m[key] = made; return made; }
        Json.Map video = In(all, "video"), hlae = In(video, "hlae"); void Path(Json.Map m, string key, string on, string name) { if (!IsChanged(key)) return; m[on] = this[key].Length > 0; m[name] = this[key]; }
        Path(hlae, HlaeFile, "customLocationEnabled", "customExecutableLocation"); Path(hlae, HlaeFolder, "configFolderEnabled", "configFolderPath"); if (IsChanged(HlaeParameters)) hlae["parameters"] = this[HlaeParameters]; if (IsChanged(Launch)) In(all, "playback")["launchParameters"] = this[Launch];
        Path(In(video, "ffmpegSettings"), FfmpegFile, "customLocationEnabled", "customExecutableLocation"); return all;
    }

    /// <summary>Such as "MP4, H.264, quality 23, sound AAC", for the page.</summary>
    public string Summary
    {
        get
        {
            string Name(string key) => Choices(key).First(c => c.Value == this[key]).Name; if (this[Output] == "images") return "Every picture as a file and no video"; if (this[Encoder] != "FFmpeg") return "AVI, not packed, by VirtualDub";
            string rate = Counts(Quality, VideoRecorder.Hlae) ? $", quality {this[Quality]}" : Counts(Bitrate, VideoRecorder.Hlae) ? $", {this[Bitrate]} Mbit/s" : "";
            return $"{Name(Container)}, {Name(Codec)}{rate}, sound {Name(AudioCodec)}{(this[Output] == "video" ? "" : ", and every picture as a file")}";
        }
    }
}
