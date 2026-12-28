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
    const string Test = "Benchmark", Demo = "Choosing a demo", Record = "Watch and record", Pro = "Pro matches", Results = "Results", Graphs = "Graphs", Compare = "Compare", Sensors = "Heat and clocks", Settings = "Settings";
    public const string Values = "What the numbers mean";
    public const string Options = "Video settings";

    public static readonly IReadOnlyList<GuideEntry> All = new GuideEntry[]
    {
        new("Test.Dust2", Test, "Dust2 flight", "Plays the workshop map \"CS2 FPS BENCHMARK DUST2\". It is the same camera flight every time, so small changes to your PC show best here. CS2 is started new for each run. No FPS cap: fps_max is -1 during the test."),
        new("Test.Rounds", Test, "Its heaviest rounds", "Finds the round in which the processor works hardest. CS2 opens once and plays every round of the demo, and the heaviest ones again. The rank is the processor time of a frame in the heaviest 10 seconds in a row, so a long round does not win by being long. Before that the order is only a guess from smokes, fires, shots and players."),
        new("Test.AsRanked", Test, "Play it as when the rounds were measured", "The round is played small and with little work for the graphics card, as when its rounds were measured. So the test shows the processor. Turn it off to play the round with your own settings."),
        new("Test.Demo", Test, "A heavy round of a demo", "Plays one round of one of your own demos, seen through a player. That is closer to a real match than the map, with smokes, fires and ten players, and harder on the processor. Only runs of the same demo, round and player are compared."),
        new("Test.Runs", Test, "Scored runs of each side", "How often each side is measured: before your change and after it. No two runs are equal, so one run cannot tell a real change from chance. 3 is a good start. 5 or more find smaller differences and take longer."),
        new("Test.Details", Test, "Driver delays", "One more run that looks for drivers that keep the processor busy for too long (DPC latency). That causes stutter. It costs some FPS, so this run never counts."),
        new("Test.HwEnd", Test, "Heat and clocks", "One more run that writes down clocks, temperatures, power and load. It shows whether the PC got too hot or did not reach its clocks. It never counts either."),
        new("Test.HwOnly", Test, "Only the sensor run", "Adds heat and clocks to a test that you have already measured, or measures them alone. Nothing is scored."),
        new("Test.Already", Test, "I already made the change", "The app then measures only once and compares with the newest test before it. A PC can differ by several percent from one hour to the next, so measuring before and after the change in one go gives the better answer. If you can undo the change easily, leave this off."),
        new("Test.Name", Test, "Name of this test", "What you change, such as \"new driver\" or \"XMP on\". All runs are saved under this name, and Compare, Graphs and Results show it. The runs before the change get the same name with \"before\". Without a name the test gets the date."),
        new("Test.Size", Test, "Dust2 resolution", "The resolution during the Dust2 test. A low one such as 1280 x 720 makes the processor and the memory the limit, which is best for testing them. Use your own one to see what you get in a game. Your saved resolution comes back afterwards."),
        new("Test.WarmUp", Test, "Warm-up run", "Plays the map once before anything counts, so that the first scored run does not begin with a colder PC than the others. It takes about 3 more minutes."),
        new("Test.OwnSize", Test, "Play at my own resolution", "Plays the demo at the resolution that you use in CS2. Off uses the one that is set in CS Demo Manager. Runs at different resolutions cannot be compared."),
        new("Test.Apps", Test, "Close background apps", "Shows which apps run and closes the ones that you tick, so they do not disturb the test. Drivers, anti-cheat and Windows are never closed. The same button brings the apps back."),

        new("Demo.File", Demo, "Demo", "The .dem file of a match. Choose one yourself, or press \"Suggest a demo\": it looks through your demos for the hardest moment."),
        new("Demo.Player", Demo, "Player", "Through whose eyes the demo is seen. The app finds you by your Steam account. Another view shows other things on the screen, so it gives other FPS."),
        new("Demo.Part", Demo, "Part", "Which part of the demo is played. The hardest round is the heaviest one for your CPU. Before the rounds of a demo were measured, it is only predicted from smokes, fires, shots and players. For a video you can also take all kills or deaths of the player, all rounds until death, or the whole match."),
        new("Demo.Rounds", Demo, "Only some rounds", "Limits the kills, deaths or rounds in a video to the ones that are named here. Write their numbers with commas, or two numbers with a line between them, such as 3, 7, 12-15. Empty takes all rounds."),
        new("Demo.SeenFrom", Demo, "Seen from", "Through whose eyes a kill or death is shown in a video. \"The enemy\" shows a kill as the player who dies sees it, and a death as the player who makes the kill. When two are close together, the view changes halfway between them."),

        new("Record.Page", Record, "Watch or record a demo", "Makes a video of a demo with your own crosshair, viewmodel, HUD and graphics, or opens it in CS2 to look at. CS Demo Manager plays the demo for a video and records it. This is not a test, and your results do not change. Do not use the PC while a video is made."),
        new("Record.Watch", Record, "Watch in CS2", "Opens the demo in CS2 to look at it first. A second window beside the game goes to any round, pauses, and marks the parts you want. When you are done, CS2 closes and only these parts are recorded, with the settings of this page. What you marked is kept until its video is made. CS2 opens in Fullscreen Windowed for this, and your own CS2 settings do not change."),
        new("Record.Size", Record, "Size and frames per second", "The size of the video and how many pictures each second has. 60 FPS is right for YouTube, more is for slow motion. The video is always smooth, however fast your PC is, because CS2 waits for every picture. A size that is not 16:9, such as 1280 x 960, is stretched to 16:9 in the finished video. \"Shape of the picture\" in the video settings changes that. Any other rate can be typed there."),
        new("Record.Sound", Record, "Game sound", "Records what the player heard: steps, shots and grenades."),
        new("Record.Voices", Record, "Player voices", "Adds what the players said to each other, when the demo has it. Not every demo does. Ask before you publish the voices of others."),
        new("Record.XRay", Record, "X-ray", "Shows the outlines of all players through walls, as spectators see them."),
        new("Record.KillFeed", Record, "Hide everything but the kill feed", "Hides the radar, health, ammunition and the rest. Only the kills at the top right stay. Good for clips."),
        new("Record.Config", Record, "Cfg file", "A file with console commands that CS2 runs before the recording, such as your autoexec.cfg. Press Browse and choose any .cfg file, it does not have to be in the folder of CS2. It wins over your saved settings. Leave the box empty for none."),
        new("Record.Commands", Record, "Console commands", "Commands only for this video, one per line. They come last, so they win over the cfg file. For example: cl_drawhud 0 hides the HUD, viewmodel_fov 68 moves the weapon."),
        new("Record.Folder", Record, "Save in", "The folder for finished videos. While it records, the unfinished files are there too, so take a drive with enough space."),
        new("Record.Recorder", Record, "Record with", "HLAE takes the pictures out of the game and packs them at once. It needs little space, but often an update after one of CS2. CS2 itself needs no other tool in the game, but writes every picture as a file first, which is many gigabytes."),
        new("Record.FileName", Record, "File name", "Leave it empty, and the app names the video after the map, what is recorded and the time. Or write your own name. {map}, {player}, {round}, {date} and the others below it are filled in for each video. A video that is already there is never replaced: the new one gets a number behind its name."),
        new("Record.Players", Record, "Players in the video", "Gives a player another name in the video, hides or highlights the kills of a player in the feed, or mutes a voice. Names and kills need HLAE, and voices need \"Player voices\". It counts for this demo only, and is there again when you choose the demo another time."),
        new("Record.Presets", Record, "Presets", "Saves all video settings of now under a name, such as \"Montage 4K\" or \"Discord\", so that one press brings them back. The size and the rate are in it too. The folder and the players are not, because they belong to this PC and to one demo."),
        new("Record.Settings", Record, "Video settings", "Everything that CS Demo Manager, HLAE and FFmpeg can do for a video: file type, codec, quality, sound, single pictures, names of players, seconds around a kill and more. \"Change\" opens them beside this. What you do not change stays as it is in CS Demo Manager."),

        new("Pro.Page", Pro, "Pro matches", "Professional CS2: which events run, what comes next, and all matches since the last Major. The pages of HLTV are shown here. Open a match, press its demo download, and the app unpacks the demo into C:\\Demos\\Pro and rates every round. Only HLTV and FACEIT can be opened. Ads are blocked through the DNS of AdGuard, and cookies are accepted unless Windows is set to block them. With a free key you get tables of the app instead."),
        new("Pro.Lan", Pro, "Only LAN events", "Shows only events that are played on site, at least in part. Without it, online leagues and cups are listed too. The very smallest cups are never listed."),
        new("Pro.Score", Pro, "Rounds and players of a demo", "The same rank as when you choose a demo for a test: 1 is the heaviest round for the CPU. \"predicted\" is a guess from smokes, fires, shots and players, and milliseconds were measured on this PC. \"Test\" takes the round to the Benchmark page, so you can measure your PC with it. A rank says nothing about how well somebody played. \"Players\" counts kills and deaths in this demo."),

        new("Pro.Confirmed", Pro, "Whether a demo is a real match", "Confirmed: a source has one finished match of the two teams in this demo, at that time, with a possible score. PandaScore and FACEIT are asked with your own keys. A demo from an HLTV page in this app is compared with the title of that page. The name of a file proves nothing. What is not confirmed says why, and is asked about again after 1, 6 and then every 24 hours, never beside a test."),
        new("Pro.Faceit", Pro, "Best players on FACEIT", "The ten best players of every region, from FACEIT's own ranking. \"Get demo\" looks for the last match of a player that has a demo and opens its page. Press \"Watch demo\" there, because FACEIT does not let programs download demos. The rest is done here. FACEIT keeps demos for about a month. Without a key, FACEIT's own pages are shown instead."),

        new("Results.Page", Results, "Results", "Every scored run. Click on a head to sort. The runs of one test are one set. Hold Ctrl to choose several runs. \"Compare\" holds the chosen set against its baseline, \"See every frame\" draws the runs, and \"Rename\" gives a set another name."),
        new("Results.Search", Results, "Search", "Shows only the runs whose name or note has these letters."),
        new("Results.Note", Results, "Note", "Write down what you changed before this set. It is saved by itself, and Compare shows it too."),
        new("Results.Average", Results, "Average of each set", "The average of all runs of a set, so sets can be seen at a glance. Use Compare to find out whether a difference is real."),

        new("Graphs.Page", Graphs, "Graphs", "Shows how a run went, frame by frame. Turn the mouse wheel to zoom and drag to move. All graphs move together, so a stutter can be found in every one. A high peak in the frame time is a stutter."),
        new("Graphs.Views", Graphs, "Views and Customize", "\"Customize\" chooses which graphs, numbers and limits are shown. \"Views\" saves such a choice under a name and brings it back later."),

        new("Compare.Page", Compare, "Is it real?", "A change is only better or worse when every run of one test beats every run of the other. It can still be chance or the PC itself, because heat or another program can move the FPS by some percent within a day. So the answer names the range of the real change. When it can also be none, it is \"not certain\", and \"Test both in turns\" measures both sides again. \"But tiny\" means under 2 percent, which hardly anybody notices."),
        new("Compare.View", Compare, "View", "What is compared. The overview has the FPS. The others show latency, how evenly the frames came, how fast each core of the processor was, which drivers disturbed, and every sensor."),

        new("Sensors.Page", Sensors, "Heat and clocks", "Clocks, temperatures, power and load during the sensor run of a test. It is a run of its own that does not count, so these values are not from the scored runs. Click on a row to see its course below. Look at clocks that drop and at values marked with \"!\", which are near a limit. \"Clock really reached\" shows for each core whether it does what its clock promises. Under 97 % it is stretching."),
        new("Sensors.Other", Sensors, "Also show", "Lays a second value over the chosen one, for example the power over the clock. When a clock drops at the moment the temperature rises, heat is a likely cause. Two values with different units each have their own scale, so compare when they change and not how high they are."),

        new("Settings.Sky", Settings, "Moving sky", "Only decoration. It always stands still during a test, so it cannot change a result."),
        new("Settings.Colors", Settings, "Colors of the sets", "A set has the same color in all graphs. This gives every set its first color again."),
        new("Settings.Power", Settings, "High performance during tests", "Lets the processor stay at high clocks while a test runs. Your own power plan comes back afterwards, also after a crash. Use the same choice for all sets that you want to compare."),
        new("Settings.LatencyRuns", Settings, "Latency runs", "The longest delay of a driver differs from run to run, so one run says little. Three give a steadier average. Each one starts CS2 once more, and your scores do not change."),
        new("Settings.Input", Settings, "What stops a test", "While a test runs, the app watches whether somebody uses the PC, because that changes the result. At first one small bump of the mouse is forgiven. If your desk shakes, forgive more. Every movement is written into the log, so you can see which run it was."),
        new("Settings.Overlay", Settings, "Overlay while you watch a demo", "Shows the latency of the PC, the load of processor and graphics card, and the FPS above CS2. It only shows when you open a demo with Watch in CS2, never in a match or a test. It costs a few FPS and is not in your videos."),
        new("Settings.Watch", Settings, "Watch in CS2", "Off hides the button Watch in CS2 on the Demos page, for whoever only records whole rounds. Parts are then chosen in the list of rounds, as before. Nothing else changes."),
        new("Settings.OverlayValues", Settings, "Values in the overlay", "Leave out what you do not need, so that the box covers less of the game. When no value is ticked, no overlay is shown."),
        new("Settings.UseLeetify", Settings, "Ask Leetify", "With it, Leetify is asked about your last matches when you open Suggest a demo. Off sends nothing and keeps your key, so you can turn it on again without typing it."),
        new("Settings.WatchWarning", Settings, "Warning before a demo opens", "Explains before each demo that CS2 runs without VAC and that the overlay lies above it. Turn it on again here after you have hidden it."),
        new("Settings.Sound", Settings, "Sound at the end", "Tests can take a long time, and the window is hidden meanwhile. The sound is that of Windows and follows its volume. A test that you stop yourself makes none."),
        new("Settings.Latency", Settings, "Our own latency monitor", "Measures how long drivers keep the processor busy, like LatencyMon, but without another program to install. It is on at first. Do not compare its values with those of LatencyMon."),
        new("Settings.Sensors", Settings, "Our own sensor log", "Reads clocks and temperatures instead of HWiNFO64. For that it needs the signed driver PawnIO. Anti-cheat programs can have their own opinion of drivers, so close it before you play."),
        new("Settings.Frames", Settings, "Our own frame recorder", "Writes down every frame, as PresentMon from CapFrameX does, but without CapFrameX. Both are built from the same source, so the results fit together."),
        new("Settings.Demos", Settings, "Our own demo player", "Reads and plays demos in tests without CS Demo Manager, and installs nothing into CS2. It is on at first, because its runs differ much less from each other. Videos still need CS Demo Manager."),
        new("Settings.Needed", Settings, "Programs that are needed", "Which programs your choices need, and whether they are there. What is missing has a button that opens its page."),
        new("Settings.Folder", Settings, "Results and recordings", "Where all results are. \"Change\" copies them to another folder, for example on a larger drive, and uses that from then on. The old ones stay until you delete them. Copy this folder to keep your results or to take them to another PC."),
        new("Settings.File", Settings, "Your settings", "Saves graphs, views, colors, tools, video settings and their presets to one file, and loads them again on this or another PC. Keys, folders, the last demo and the size of the window are not in it, because they belong to one PC."),
        new("Settings.Leetify", Settings, "Leetify key", "Optional. Leetify knows how many grenades your last matches had, so the hardest demos are found faster. Your Steam ID is sent for that. Without a key nothing is sent."),
        new("Settings.Pro", Settings, "Pro matches", "The part of Demos with professional matches, FACEIT and pro demos. Off takes it away, closes its browser and asks nobody anything. Demos that you already have stay on this PC."),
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
        new("Value.Change", Values, "Change from frame to frame", "How much each frame differs in length from the one before, on average. When it is small, the frames come evenly and the game feels smooth. Two PCs with the same FPS can differ here."),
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
