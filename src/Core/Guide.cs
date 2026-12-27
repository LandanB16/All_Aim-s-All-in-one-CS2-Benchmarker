using System;
using System.Collections.Generic;
using System.Linq;

namespace Cs2Benchmark.Core;

/// <summary>One explanation of the mini guide.</summary>
/// <param name="Topic">What a question mark in the app asks for.</param>
/// <param name="Page">The page that it belongs to.</param>
public sealed record GuideEntry(string Topic, string Page, string Title, string Text);

/// <summary>What the question marks in the app say. All of it is also in one list, so it can be read and searched like a small manual.</summary>
public static class Guide
{
    const string Test = "Test", Demo = "Choosing a demo", Record = "Record", Pro = "Pro events", Results = "Results", Graphs = "Graphs", Compare = "Compare", Sensors = "Sensors", Settings = "Settings", Values = "What the numbers mean";
    public const string Options = "Recording options";

    public static readonly IReadOnlyList<GuideEntry> All = new GuideEntry[]
    {
        new("Test.Dust2", Test, "Dust2 benchmark map", "Plays the workshop map \"CS2 FPS BENCHMARK DUST2\". It is the same camera flight every time, so small changes to your PC show best here. CS2 is started new for each run. No FPS cap: fps_max is -1 during the test."),
        new("Test.Demo", Test, "Demo playback", "Plays a part of one of your own demos, seen through a player. That is closer to a real match than the map, with smokes, fires and ten players. Only compare runs of the same demo and the same part."),
        new("Test.Full", Test, "Benchmark", "The normal test: some scored runs, and after them the extra runs that you tick below. The scores come from the first ones only."),
        new("Test.Runs", Test, "Scored runs per test", "How often each test is repeated. No two runs are equal, so one run cannot tell a real change from chance. 3 is a good start. 5 or more find smaller differences and take longer."),
        new("Test.Details", Test, "Latency run", "One more run that looks for drivers that keep the processor busy for too long (DPC latency). That causes stutter. It costs some FPS, so this run never counts."),
        new("Test.HwEnd", Test, "Sensor run at the end", "One more run that writes down clocks, temperatures, power and load. It shows whether the PC got too hot or did not reach its clocks. It never counts either."),
        new("Test.HwOnly", Test, "Only the sensor tests", "Adds sensor values to a set that you have already measured, or measures them alone. Nothing is scored."),
        new("Test.Name", Test, "Name", "All runs of this test are saved as one set under this name. Say what is different, such as \"new driver\" or \"XMP on\". Results, Graphs and Compare show it."),
        new("Test.Size", Test, "Dust2 resolution", "The resolution during the Dust2 test. A low one such as 1280 x 720 makes the processor and the memory the limit, which is best for testing them. Use your own one to see what you get in a game. Your saved resolution comes back afterwards."),
        new("Test.WarmUp", Test, "Warm-up run", "Plays the map once before anything counts, so that the first scored run does not begin with a colder PC than the others. It takes about 3 more minutes."),
        new("Test.OwnSize", Test, "Play at my own resolution", "Plays the demo at the resolution that you use in CS2. Off uses the one that is set in CS Demo Manager. Runs at different resolutions cannot be compared."),
        new("Test.Apps", Test, "Close background apps", "Shows which apps run and closes the ones that you tick, so they do not disturb the test. Drivers, anti-cheat and Windows are never closed. The same button brings the apps back."),

        new("Demo.File", Demo, "Demo", "The .dem file of a match. Choose one yourself, or press \"Suggest a demo\": it looks through your demos for the hardest moment."),
        new("Demo.Player", Demo, "Player", "Through whose eyes the demo is seen. The app finds you by your Steam account. Another view shows other things on the screen, so it gives other FPS."),
        new("Demo.Part", Demo, "Part", "Which part of the demo is played. The hardest round has the most smokes, fires and grenades at once. For a video you can also take all kills of the player, all rounds until death, or the whole match."),

        new("Record.Page", Record, "Record", "Makes a video of a demo with your own crosshair, viewmodel, HUD and graphics. CS Demo Manager plays the demo in CS2 and records it. This is not a test, and your results do not change. Do not use the PC until CS2 has closed."),
        new("Record.Size", Record, "Size and frames per second", "The size of the video and how many pictures each second has. 60 FPS is right for YouTube, more is for slow motion. The video is always smooth, however fast your PC is, because CS2 waits for every picture. Any other rate can be set in the recording options."),
        new("Record.Sound", Record, "Game sound", "Records what the player heard: steps, shots and grenades."),
        new("Record.Voices", Record, "Player voices", "Adds what the players said to each other, when the demo has it. Not every demo does. Ask before you publish the voices of others."),
        new("Record.XRay", Record, "X-ray", "Shows the outlines of all players through walls, as spectators see them."),
        new("Record.KillFeed", Record, "Hide everything but the kill feed", "Hides the radar, health, ammunition and the rest. Only the kills at the top right stay. Good for clips."),
        new("Record.Config", Record, "Cfg file", "A file with console commands that CS2 runs before the recording, such as your autoexec.cfg. Press Browse and choose any .cfg file, it does not have to be in the folder of CS2. It wins over your saved settings. Leave the box empty for none."),
        new("Record.Commands", Record, "Console commands", "Commands only for this video, one per line. They come last, so they win over the cfg file. For example: cl_drawhud 0 hides the HUD, viewmodel_fov 68 moves the weapon."),
        new("Record.Folder", Record, "Save in", "The folder for finished videos. While it records, the unfinished files are there too, so take a drive with enough space."),
        new("Record.Recorder", Record, "Record with", "HLAE takes the pictures out of the game and packs them at once. It needs little space, but often an update after one of CS2. CS2 itself needs no other tool in the game, but writes every picture as a file first, which is many gigabytes."),
        new("Record.Options", Record, "All recording options", "Everything else that CS Demo Manager, HLAE and FFmpeg can do: file type, codec, quality, sound, single pictures, names of players, seconds around a kill and more. What you do not change stays as it is in CS Demo Manager."),

        new("Pro.Page", Pro, "Pro events", "Professional CS2: which events run, what comes next, and all matches since the last Major. The pages of HLTV are shown here. Open a match, press its demo download, and the app unpacks the demo into C:\\Demos\\Pro and rates every round. Only HLTV and FACEIT can be opened. Ads are blocked through the DNS of AdGuard, and cookies are accepted unless Windows is set to block them. With a free key you get tables of the app instead."),
        new("Pro.Lan", Pro, "Only LAN events", "Shows only events that are played on site, at least in part. Without it, online leagues and cups are listed too. The very smallest cups are never listed."),
        new("Pro.Score", Pro, "Rounds and players of a demo", "The same score as when you choose a demo for a test. It says how much CS2 has to draw in a round, compared with the other rounds of this match. \"Test\" takes the round to the Test page, so you can measure your PC with it. A score is no measure for how well somebody played. \"Players\" counts kills and deaths in this demo."),

        new("Pro.Faceit", Pro, "Best players on FACEIT", "The ten best players of every region, from FACEIT's own ranking. \"Get demo\" looks for the last match of a player that has a demo and opens its page. Press \"Watch demo\" there, because FACEIT does not let programs download demos. The rest is done here. FACEIT keeps demos for about a month. Without a key, FACEIT's own pages are shown instead."),

        new("Results.Page", Results, "Results", "Every scored run. Click on a head to sort. The runs of one test are one set. Hold Ctrl to choose several runs. \"Show in graphs\" draws them, \"Copy\" puts the numbers into a spreadsheet, and \"Rename\" gives a set another name."),
        new("Results.Search", Results, "Search", "Shows only the runs whose name or note has these letters."),
        new("Results.Note", Results, "Note", "Write down what you changed before this set. It is saved by itself, and Compare shows it too."),
        new("Results.Average", Results, "Average of each set", "The average of all runs of a set, so sets can be seen at a glance. Use Compare to find out whether a difference is real."),

        new("Graphs.Page", Graphs, "Graphs", "Shows how a run went, frame by frame. Turn the mouse wheel to zoom and drag to move. All graphs move together, so a stutter can be found in every one. A high peak in the frame time is a stutter."),
        new("Graphs.Views", Graphs, "Views and Customize", "\"Customize\" chooses which graphs, numbers and limits are shown. \"Views\" saves such a choice under a name and brings it back later."),

        new("Compare.Page", Compare, "Compare", "Says whether a change made CS2 faster. \"Before\" and \"After\" are two sets. A result only counts as better or worse when every run of one set beats every run of the other. Otherwise it is too close to call, and more runs can help."),
        new("Compare.View", Compare, "View", "What is compared. The overview has the FPS. The others show latency, how evenly the frames came, how fast each core of the processor was, which drivers disturbed, and every sensor."),

        new("Sensors.Page", Sensors, "Sensors", "Clocks, temperatures, power and load during the sensor run of a test. Click on a row to see its course below. Look at clocks that drop and at temperatures near the limit."),

        new("Settings.Sky", Settings, "Moving sky", "Only decoration. It always stands still during a test, so it cannot change a result."),
        new("Settings.Colors", Settings, "Colors of the sets", "A set has the same color in all graphs. This gives every set its first color again."),
        new("Settings.Power", Settings, "High performance during tests", "Lets the processor stay at high clocks while a test runs. Your own power plan comes back afterwards, also after a crash. Use the same choice for all sets that you want to compare."),
        new("Settings.Latency", Settings, "Our own latency monitor", "Measures how long drivers keep the processor busy, like LatencyMon, but without another program to install. Do not compare its values with those of LatencyMon."),
        new("Settings.Sensors", Settings, "Our own sensor log", "Reads clocks and temperatures instead of HWiNFO64. For that it needs the signed driver PawnIO. Anti-cheat programs can have their own opinion of drivers, so close it before you play."),
        new("Settings.Frames", Settings, "Our own frame recorder", "Writes down every frame, as PresentMon from CapFrameX does, but without CapFrameX. Both are built from the same source, so the results fit together."),
        new("Settings.Demos", Settings, "Our own demo player", "Reads and plays demos in tests without CS Demo Manager, and installs nothing into CS2. Videos still need CS Demo Manager."),
        new("Settings.Needed", Settings, "Programs that are needed", "Which programs your choices need, and whether they are there. What is missing has a button that opens its page."),
        new("Settings.Folder", Settings, "Results and recordings", "Where all results are. Copy this folder to keep them or to take them to another PC."),
        new("Settings.Leetify", Settings, "Leetify key", "Optional. Leetify knows how many grenades your last matches had, so the hardest demos are found faster. Your Steam ID is sent for that. Without a key nothing is sent."),
        new("Settings.Pro", Settings, "Pro events page", "The page with professional matches, FACEIT and pro demos. Off takes it out of the navigation, closes its browser and asks nobody anything. Demos that you already have stay on this PC."),
        new("Settings.ProWeb", Settings, "Browser on the page", "A Chromium view that only opens HLTV and FACEIT. Off never starts it. Then you need a key for the tables, or you add demos from a file. It is always closed when you leave the page, so it never runs beside a test."),
        new("Settings.ProAds", Settings, "Block ads", "The free DNS of AdGuard is asked about every address on a page outside of the site itself, and those with ads are not loaded. AdGuard sees these addresses. The network settings of Windows do not change."),
        new("Settings.ProCookies", Settings, "Answer cookie banners", "Presses accept on cookie banners. If cookies are blocked in the Internet Options of Windows or by a rule for Edge, or if Do Not Track is on there, it presses reject. Off leaves every banner to you."),
        new("Settings.ProTables", Settings, "Tables with your own keys", "With a free key of PandaScore or FACEIT, the page shows tables of the app instead of the web pages. Off keeps your keys, but nothing is sent to these two and the web pages are shown."),
        new("Settings.Updates", Settings, "Updates", "Asks GitHub whether there is a newer version. It only happens when you press the button, and nothing is installed by itself."),

        new("Value.Average", Values, "Average FPS", "How many frames came each second over the whole test. Higher is better. It says little about stutter."),
        new("Value.Low", Values, "1% low and 0.1% low", "The FPS of the slowest 1% and 0.1% of all frames. They show how bad the bad moments are, which you feel more than the average. Higher is better. The 0.1% low jumps more from run to run."),
        new("Value.P1", Values, "1st percentile FPS", "99 of 100 frames were faster than this. It is similar to the 1% low, but a few very long frames do not change it."),
        new("Value.Frame", Values, "Frame time", "How many milliseconds one frame took. 1000 divided by it is the FPS: 2.5 ms are 400 FPS. Even frame times feel smooth. The median is the usual frame, the 99th percentile one of the slow ones."),
        new("Value.Slow", Values, "Slow frames", "Frames that took more than 2.5 times as long as the usual one. Each can be felt as a small stutter."),
        new("Value.Busy", Values, "CPU and GPU time", "How long the processor and the graphics card worked on a frame. The one that needs longer is the limit. In CS2 that is mostly the processor."),
        new("Value.Latency", Values, "Latency", "The time from the start of a frame until it is on the screen. Lower means that your mouse is seen earlier."),
        new("Value.Dpc", Values, "DPC", "Short work of drivers that everything else has to wait for. Under 0.5 ms is good. Above 1 ms can cause stutter or crackling sound, and the name of the driver shows what to update.")
    }.Concat(VideoOptions.All.Select(o => new GuideEntry(o.Key, Options, o.Name, o.Help))).ToList();

    public static GuideEntry Of(string topic) => All.FirstOrDefault(e => e.Topic == topic) ?? throw new ArgumentException($"The guide does not know '{topic}'", nameof(topic));

    /// <summary>The entries that have all words of a search, in any order.</summary>
    public static IReadOnlyList<GuideEntry> Find(string search)
    {
        string[] words = search.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return All.Where(e => words.All(w => $"{e.Page} {e.Title} {e.Text}".IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
    }
}
