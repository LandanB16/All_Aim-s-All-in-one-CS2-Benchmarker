<p align="center">
  <img src="docs/readme/hero.png" width="1000" alt="CS2 Benchmark. Measure your PC in Counter-Strike 2, change one thing, and see if it helped.">
</p>

CS2 Benchmark starts Counter-Strike 2 for you, plays the same scene several times, records every frame, and compares two setups: a driver, a Windows setting, an undervolt. You press Start once and take your hands off the mouse. It also measures which round of your own demos is hardest on your processor, and can record demos as a video.

**[Download](https://github.com/LandanB16/All_Aim-s-All-in-one-CS2-Benchmarker/releases)** · [Step by step](#step-by-step) · [Graphs](#graphs) · [Your demos](#your-demos) · [What it can do](#what-it-can-do) · [The Dust2 benchmark](#the-dust2-benchmark) · [Known limits](#known-limits) · [About me](#about-me)

## Step by step

### 1. Install what it needs

You need Windows (tested on Windows 11), administrator rights, and these programs. .NET Framework 4.8, which the app is made with, is part of Windows 11.

| Program | Needed for | Where it must be |
|---|---|---|
| Steam and CS2 | everything | anywhere, the app finds both |
| [CapFrameX](https://www.capframex.com/) | everything, it brings the frame recorder PresentMon 2.6.1 | `C:\Program Files\CapFrameX` |
| [CS2 FPS BENCHMARK DUST2](https://steamcommunity.com/sharedfiles/filedetails/?id=3240880604) | the Dust2 test | subscribe to it in the Steam Workshop |
| [CS Demo Manager](https://cs-demo-manager.com/) | videos | its default folder, set up once |
| [LatencyMon](https://www.resplendence.com/latencymon) | only when `cs2-latency` is off | `C:\Program Files\LatencyMon` |
| [HWiNFO64](https://www.hwinfo.com/) | the sensor run (optional) | `C:\Program Files\HWiNFO64`, started once and closed |

**The app also brings its own programs for these four.** `cs2-demo` and `cs2-latency` are on from the first start, the other two are off. Settings, Tools changes that. With one that is on, the outside program is not needed.

| Own program | Instead of | Needs |
|---|---|---|
| `cs2-frames` | CapFrameX | nothing. It is built from the same source, and its results can be compared with the old ones |
| `cs2-latency` | LatencyMon | nothing. It sees more than LatencyMon, so the two cannot be compared |
| `cs2-sensors` | HWiNFO64 | the driver [PawnIO](https://pawnio.eu). It shows fewer values than HWiNFO64, but all that the comparisons use |
| `cs2-demo` | CS Demo Manager, in demo tests | nothing. Its runs differ much less from each other, so do not compare them with older ones. Videos still need CS Demo Manager |

They are in `bin\tools` and also work from the command line; `--help` explains each. How they compare with the originals is in [docs/roadmap.md](docs/roadmap.md).

### 2. Open it

1. Extract the whole zip to a folder you can write to. Your results are saved there. Keep `CS2 Benchmark.exe` and the folder `bin` together.
2. Double-click `CS2 Benchmark.exe` and accept the administrator prompt.

The app is not signed, so Windows can warn you about an unknown publisher the first time. Click "More info", then "Run anyway".

**You had the older version?** Put `CS2 Benchmark.exe` and `bin` into its folder. The app finds your results there.

### 3. Say what you want to change

Start Steam. Close CS2, LatencyMon and HWiNFO64. The very first time, the app only measures your PC as it is. After that, its first page asks what you are changing:

<p><img src="docs/readme/step-setup.png" width="1000" alt="The Benchmark page with numbered marks: the name of the change, what is measured, what is recorded beside it, closing background apps, and Start."></p>

1. **Name.** What you are about to change, such as `XMP on`.
2. **Measure with.** The Dust2 flight, a heavy round of one of your demos, or both.
3. **Also record.** Driver delays and sensors, in runs of their own that never count.
4. **Background apps.** You choose what to close, and the same button brings it all back. The app remembers your choice. "Hide" is off at first. Save your work before you tick it, because an app whose window cannot be hidden is then closed by force.
5. **Start.**

The app measures your PC first, says "Now make your change", and measures again when you have made it. Both sides are then from the same hour, because a baseline of last week says little about today. You can restart Windows in between. Did you make the change already? Tick "I already made the change", and only one side is measured. The number of runs and the resolution are under "More options".

### 4. Take your hands off

<p><img src="docs/readme/step-hands.png" width="1000" alt="The question before a test starts, and the eclipse whose rim burns further as the tests progress."></p>

The window hides itself while CS2 runs. One small mouse movement is forgiven. A second one, or any key, click or turn of the wheel, stops all tests and puts your settings back. That is also how you stop early: press any key. Settings can forgive more or fewer movements.

### 5. Read the answer

Compare opens by itself with the answer in one sentence.

<p><img src="docs/readme/step-compare.png" width="1000" alt="The Compare page with the answer in one sentence, every run as a dot, and the change of the main values."></p>

Every dot is one run. Blue is better, orange is worse. **Too close to call** means the runs of both sides overlap, so the difference may be chance. With three runs each, about 1 in 10 values would still be called better or worse without any real change, so look at several of them together; five runs each make that 1 in 126. When the answer is not certain, "Test both in turns" measures both again, alternating. The lines below it say what stands out and what to try next.

The example compares two real sets from the same day. The evening set averaged 6.3% fewer FPS than the morning one, and nothing that is known had changed. That is why the app measures both sides in one go.

**Results** keeps every run of every test. A test that you choose there is also the one on Compare and Graphs.

<p><img src="docs/readme/step-results.png" width="1000" alt="The Results page with every run in a table and the average of each set in a graph."></p>

| Number | What it means |
|---|---|
| Average FPS | All frames divided by the time they took |
| 1% low, 0.1% low | The average FPS of the slowest 1% and 0.1% of frames, calculated like CapFrameX's "low average" |
| Longest frame | The worst single hitch |
| Latency | The PC latency PresentMon measures. The table shows the median |

## Graphs

Every run keeps all of its frames, so you can look at any moment of it: frame time, FPS, latency, CPU and GPU time, how the frames are spread, and more. Drag to move, hold Shift and drag to zoom in, turn the wheel for both. Choose which graphs you see and where they are, and lay several runs over each other. "Heat and clocks" beside the frames shows the sensors.

<p><img src="docs/readme/graphs.png" width="1000" alt="The Graphs page with the averages, frame times and spread of two runs."></p>

Rings mark the stutters. A click on one, or on a row of the slowest frames, goes there in every graph and says what took so long: the CPU, the GPU or something else.

<p><img src="docs/readme/graphs-stutter.png" width="1000" alt="The Graphs page zoomed in on one stutter, with its details."></p>

## Your demos

Open a demo once, or drop it on the window, and every page uses it. Packed ones (`.zst`, `.gz`, `.rar`, `.zip`, `.7z`) are unpacked for you. The app reads it in a few seconds. It finds out which player is you, from the Steam accounts on this PC, and shows your view.

<p><img src="docs/readme/demo-test.png" width="1000" alt="The demo round on the Benchmark page: the demo, whose view, and the rounds with their measured processor time."></p>

**The heaviest round is measured.** CS2 opens once and plays every round of the demo, and the heaviest ones again. The rank is the processor time of a frame in the heaviest 10 seconds in a row, so a round does not win by being long, and one bad moment does not decide. Warming up, loading, other programs and frames that waited for the graphics card are kept out. For a match with 22 rounds that takes about 45 to 55 minutes, once for each demo. You can stop and go on later. For each round you see it second by second, with the smokes, fires and shots below, and how exact its number is. Until then the order is a guess from smokes, fires, shots and players, and the app calls it "predicted". How it works, and what is not known yet, is in [docs/rounds.md](docs/rounds.md).

**Then it is a test like Dust2.** The heaviest round is played at 1280x720 with little work for the graphics card, as when it was measured. You can pick any other round, player or your own resolution instead.

**Which demo to test?** "Suggest a demo" looks at all demos on your PC and puts the heaviest one first. For a demo that you have tested before, it also shows how far the 1% low was below the average.

**Before and after.** Only the same part of the same demo can be compared. So the app remembers what your last demo test measured, also after a restart, and tells you when something else is chosen.

<p><img src="docs/readme/demo-suggest.png" width="1000" alt="The dialog Suggest a demo, with all demos sorted by their hardest round, and the rounds of the chosen demo."></p>

**Leetify (optional).** With your own Leetify key in Settings, the app also names your recent match with the most grenades per round, even when its demo is not on your PC. Without a key, or with "Ask Leetify" switched off in Settings, nothing is sent to Leetify. The key is encrypted on your PC.

### Pro matches

**Pro matches**, on the Demos page, shows professional CS2: the LAN events that run now, what comes next, and every event since the last Major, with its matches, results, teams and players. At the end of 2026 that is the PGL Major Singapore 2026.

**No key is needed.** The page shows HLTV's matches, events and results and FACEIT's website in a Chromium view inside the app (Microsoft WebView2). You move around with the app's own buttons. The view is locked to those two sites, opens no popups and hides the buttons for signing in.

**Ads and cookies.** The view asks the free [AdGuard DNS](https://adguard-dns.io/) about every other address on a page and does not load those that only have ads. Your network settings stay as they are. Cookie banners are accepted for you. They are refused if cookies are blocked in the Internet Options of Windows or by a rule for Edge, or if "Do Not Track" is on there.

**Getting a demo.** Open a match and press its demo download. The app saves the file, unpacks it into `C:\Demos\Pro` and reads it. If FACEIT wants you to sign in for a demo, "Open in browser" shows the page in your own browser, and the app still finds the finished download. "Add file" takes in demos that you already have.

**Is it a real match?** The name of a file proves nothing. The app reads the teams, the map and the score out of the demo and asks a source for a finished match that fits to them: PandaScore, FACEIT, or the HLTV page from which you downloaded it in the app. Only then "-unverified" leaves its name. Else it says why, and asks again by itself after 1 and 6 hours, then every day. Demos that you had before are checked too. PandaScore and FACEIT need a free key for that.

**Testing with it.** "Test round" takes a round to the Benchmark page, and "Record it" to "Watch and record". "Players" counts kills and deaths in the demo.

**With free keys** you get the app's own tables instead of the web pages. "Key" asks for them:

- [PandaScore](https://www.pandascore.co/) for events, teams and results. The free plan is enough and has no player statistics, which is why those are counted from the demos.
- [FACEIT for developers](https://developers.faceit.com/) for the ten best players of every region, each with a button for the latest demo. Make an app in the App Studio, and a client side key under API Keys. FACEIT keeps demos for about a month.

Both keys are encrypted on your PC.

**Switches.** Under Settings, "Pro matches", you can turn off the whole page, its browser, the ad filter, the answers to cookie banners and the tables.

### Record a video

The Demos page makes a video of a round, of all your kills or deaths, of all your rounds or of the whole match. Kills, deaths and rounds can be limited to some rounds, such as 3, 7, 12-15, and a kill can be seen through the eyes of the enemy. CS2 opens, plays the demo and closes by itself, with your own graphics, crosshair, viewmodel and HUD. You can choose any cfg file and add console commands. This is no test: nothing is measured, and your results stay as they are.

**Watch first, then record.** "Watch in CS2" opens the demo in the game, with a second window beside it, on your second screen if you have one. It goes to any round, pauses, changes the speed and marks the parts you want: whole rounds, or from "Start here" to "End here" (Ctrl+Alt+R in the game). Then CS2 closes and only these parts are recorded. What you marked is kept until its video is made. CS2 opens in Fullscreen Windowed for this, whatever you use otherwise, so that the overlay is visible. Only the copy of the settings that this CS2 gets is changed, not your own. The overlay is a window of its own: nothing is put into the game, and its memory is not read. It shows latency, CPU load, GPU load and FPS. Settings turns all of this off, or only the overlay or some of its values. It is not in the video, and it never shows in a match or a test.

<p><img src="docs/readme/record.png" width="1000" alt="The Demos page with the demo and the video on the left and the rounds of the demo on the right."></p>

CS Demo Manager does the recording. The first time, it downloads the tools HLAE and FFmpeg for that.

**A size that is not 16:9**, such as 1280x960, is stretched to 16:9 in the finished video, as it looks on your screen. Black bars or the size as it was recorded can be chosen under "Shape of the picture" in the video settings.

**All video settings are on the page.** "Video settings", beside "Rounds", lists everything that CS2, CS Demo Manager, HLAE and FFmpeg can be told: your cfg file and console commands, file type, codec (also on the graphics card), quality or bitrate, sound, single pictures, one video or one for each part, names and kills of each player, the seconds around a kill, the recorder, and your own parameters for FFmpeg. A search finds a setting by its name or by what it does. A change counts at once, is marked, and can be put back alone or with all others. A setting that does nothing with your other choices is gray and says why. What you do not change is as in CS Demo Manager. Only its fixed cameras are missing, because they are saved in its own database.

**Presets.** Save all video settings under a name, such as "Montage 4K" or "Discord", and bring them back with one press. A preset keeps every value, so it makes the same video when CS Demo Manager is set up in another way. The folder, the places of HLAE and FFmpeg and the players of a demo are not in it. "Save to a file" in Settings takes your presets to another PC.

**Your own file names.** Without one, a video is named after the map, what is recorded and the time. You can write another name and put {map}, {player}, {round}, {date}, {time}, {demo}, {size} or {fps} into it. A video that is already there is never replaced: the new one gets a number behind its name.

**Recording with CS2 itself** writes every picture as a file first. So that the drive does not fill up, CS2 is closed after 3 rounds, the video of them is made, the pictures are deleted, and CS2 starts again at the next round. At the end the pieces are joined to one video. You can choose the number of rounds.

**Not sure what something does?** The "?" beside it explains it, and so does the key F1. The whole guide is under Settings.

## What it can do

- **Before and after in one go.** It measures, waits for your change, and measures again. A restart, a crash or a stop in between loses nothing.
- **Two tests.** A fixed camera flight over Dust2, or the heaviest round of your own demo, seen by you.
- **Numbers you can trust.** If another window takes over or CS2 freezes, that run is thrown away and repeated once.
- **Six comparisons.** Overview, Latency, CPU and frame pacing, Core stretching, DPC and cores, and all sensor values.
- **Clock stretching.** It checks how much of its reported clock each core really reached, corrected for the time the core slept.
- **It notices what else changed.** Each set also saves how the PC and CS2 were set up: CS2's video settings, the power plan, Windows, the processor, the memory and more. Compare names every difference. The file `pc.json` stays in the folder of the set, and has no name of you or your PC in it.
- **A warm-up run when you want one.** Tick it under "More options", and Dust2 plays once before anything counts.
- **Notes and a search.** On the Results page, write what you changed before a set, and find it again later.
- **It names a run that stands out.** One disturbed run can decide a comparison, so Results and Compare point at it.
- **It says when to stop testing.** For a close result, Compare gives the range of the real change and how many runs would settle it. For a loss, it looks in the sensor logs for heat, a power limit or a lower clock.
- **Extra runs that never count.** Latency and sensors cost FPS to measure, so they get runs of their own after the scored ones.
- **It stays out of the way.** While a test runs, its window is hidden and draws nothing.
- **No limit of the FPS.** Everything that the app starts in CS2 runs with `fps_max -1`, and your own value comes back afterwards. Demo tests from before version 3.1.0 had the limit of CS Demo Manager, 400 FPS, so do not compare them with new ones. Valve itself only names 0 for "no limit"; the log of a Dust2 test says what CS2 made of the -1.
- **High performance only while it counts.** With the switch in Settings, Windows uses that power plan during tests, and yours again afterwards. It is off at first, because it does not help every PC.
- **It cleans up.** CS2's video settings, your power plan, HWiNFO64 and CS Demo Manager are put back as they were, also after a run that was stopped, a crash or a power cut.

<p><img src="docs/readme/features-compare.png" width="1000" alt="The Latency view of the Compare page."></p>

<details>
<summary><b>Run it without the window</b></summary>

<br>

The first version of this tool, written in PowerShell, calculates the same numbers. It is not in the zip of the app, but still in this repository and in [release v1.1.0](https://github.com/LandanB16/All_Aim-s-All-in-one-CS2-Benchmarker/releases/tag/v1.1.0). Open PowerShell as administrator in its folder, with Steam open and CS2 closed.

```powershell
.\Run-Dust2-Benchmark.ps1 -Label "baseline" -Runs 3 -Width 1280 -Height 720
```

```powershell
.\Run-CS2-Benchmark.ps1 -Label "baseline" -Demo "C:\path\to\match.dem" -UseGameResolution
```

`-DryRun` checks everything without starting CS2. `-HwInfoOnly` adds a sensor run to a set you already have. All options are explained at the top of both scripts. In a demo, the scripts use the longest full-buy round, not the hardest one.

If Windows blocks the scripts, run this in the same folder:

```powershell
Get-ChildItem -Recurse | Unblock-File
```

</details>

<details>
<summary><b>Build it yourself</b></summary>

<br>

You need the [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer.

```powershell
dotnet build src/App -c Release
```

The finished app is then in `src/App/bin/Release/layout`. Two of its programs are not made with .NET and have to be built first: `src/Demos/build.cmd` needs [Go](https://go.dev) 1.27, and `src/Frames/build.cmd` needs Visual C++. You can also take them from the last run of the checks on GitHub. Without them the app works, and their switches are disabled. `dotnet test src/Tests` runs the checks, with small stand-ins for CS2 and the other programs. The same checks run on GitHub for every change.

</details>

## The Dust2 benchmark

The Dust2 test uses the workshop map [CS2 FPS BENCHMARK DUST2](https://steamcommunity.com/sharedfiles/filedetails/?id=3240880604). A camera flies over the map on a fixed path, so every run shows the same scene. The tool starts the map straight from Steam, without a demo viewer or a plugin, waits for the flight, and measures the same 110 seconds each time. Every run is a fresh start of the game.

These are three runs on my PC with nothing changed between them (December 25, 2026, CS2 1.42.0.2, 1280x720 fullscreen, NVIDIA driver 591.86):

<p><img src="docs/readme/dust2-flight-fps.png" width="1000" alt="FPS in each second of the 110 second camera flight."></p>

<p><img src="docs/readme/dust2-repeatability.png" width="1000" alt="Average FPS, 1% low and 0.1% low of the three baseline runs with their spread."></p>

So with three runs, don't trust a difference under about 1% in the average and the 1% low, or under about 3% in the 0.1% low.

| Baseline | Run 1 | Run 2 | Run 3 |
|---|--:|--:|--:|
| Average FPS | 1,090.3 | 1,090.1 | 1,086.1 |
| 1% low | 356.9 | 354.5 | 355.1 |
| 0.1% low | 310.7 | 306.6 | 305.6 |
| Longest frame | 4.19 ms | 7.63 ms | 7.75 ms |
| CPU time per frame | 0.856 ms | 0.857 ms | 0.861 ms |
| GPU time per frame | 0.669 ms | 0.666 ms | 0.670 ms |
| Latency, median | 2.11 ms | 2.07 ms | 2.11 ms |
| Slow start frame (left out) | 22.94 ms | 20.62 ms | 22.36 ms |

The CPU needs longer than the GPU in about 82% of these frames, so on this PC the test is limited by the CPU.

### The 20 ms frame, explained

Record this map with any frame time tool and you will probably find one frame of about 20 ms, while a normal one takes about 1 ms. It looks like a problem with your PC. It is almost certainly the map.

<p><img src="docs/readme/dust2-start-frame.png" width="1000" alt="Every frame around the start of the camera flight. One frame takes 20.6 ms, the others about 1 ms."></p>

**It is always at the same moment.** 15 of 18 older captures have it, within 0.04 seconds of each other. The other three started recording after it.

<p><img src="docs/readme/dust2-same-moment.png" width="1000" alt="18 captures lined up on one clock. The slow frame is at the same moment in all 15 captures that cover it."></p>

**It is the map's own script.** When the flight starts, the script prepares all 7,100 camera positions at once, with a timer for each. A CPU recording of a separate run shows where that frame goes: 83% of it is the script engine itself, and 89% with the Windows and helper code it calls. The GPU has almost nothing to do meanwhile.

<p><img src="docs/readme/dust2-script-engine.png" width="1000" alt="What the main thread of CS2 did in each millisecond. During the slow frame it is almost only the script engine."></p>

**It changes your score a little.** A recording that misses the frame looks better than one that catches it:

<p><img src="docs/readme/dust2-with-without.png" width="1000" alt="The score of one run with and without the slow frame. The 0.1% low changes most."></p>

**What to do about it:** nothing, if you use this tool. It finds the frame, reports it separately, and starts measuring half a second after it. With CapFrameX, start the capture at least one second after the camera begins to move.

<details>
<summary><b>What was ruled out</b></summary>

<br>

| Suspect | Evidence against it |
|---|---|
| GPU or graphics driver | The GPU was busy for 0.3 ms of the frame. No graphics driver code ran on CS2's main thread during it |
| Another program or Windows | Waiting and other programs took about 1 ms of the 23.6 ms |
| Driver interruptions (DPC) | The longest one LatencyMon saw during the flight was 0.25 ms. It may have started too late for the frame itself, but the CPU recording covers that moment |
| HPET | It was disabled, and the frame was still in all 13 later captures that cover the moment |
| CapFrameX | The frame is also there with CapFrameX closed |

Not tested: a changed version of the map, and why the script takes three to five times longer inside CS2 than a simplified copy of it outside.

</details>

### The regular slow frames are something else

The 1% low is about frames of 2 to 3 ms that come in step with the game tick. CS2 updates the game 64 times a second, and most of those updates cause one slower frame.

<p><img src="docs/readme/dust2-tick.png" width="1000" alt="Time between slow frames. Most are one game tick, 15.6 ms, apart."></p>

## Known limits

- **Stopping a test by input has not yet been tested with a real mouse and keyboard in CS2.**
- The demo test and "Watch in CS2" start CS2 with `-insecure`. **Restart CS2 before you play online.**
- With "Hide" ticked, apps whose windows cannot be hidden are closed by force. Unsaved work in them is lost.
- LatencyMon and HWiNFO64 are controlled by clicking their buttons, so other versions may not work. Tested with LatencyMon 7.40 and HWiNFO64 8.60.
- LatencyMon's report names only the worst driver, not all of them. On the PC of the tests it also missed about half of the DPCs and all interrupts that devices send as messages. `cs2-latency` counts all of them, and Compare, "DPC and cores" then also says which slow frames had a long driver routine at the same moment.
- `cs2-sensors` was only tested with a Ryzen 7 9800X3D and a GeForce RTX 5080.
- CS2 cannot play a demo from a folder with letters like ü or é in its path. The app tells you which demo to move.
- A CS2 update can break demo playback and videos until CS Demo Manager is updated (made for 3.21.1). `cs2-demo` uses only what CS2 itself has for demos, and installs nothing into it.
- CS Demo Manager starts CS2 with graphics settings of its own. A demo test uses your resolution, but probably not your other graphics settings. `cs2-demo` uses the same settings, so that old and new results fit together. The Dust2 test uses all of yours.
- The measuring of rounds was tried with made-up matches and with a stand-in for CS2. How steady it is in the real game is not known yet. An FPS limit or V-Sync that is set in the control panel of the graphics driver cannot be noticed.
- Some demos do not name their teams. A pro match in such a demo can only be confirmed by FACEIT, which knows the players.

## About me

I'm **All_Aim**. I play CS2 on FACEIT in North America, and I built this to take the pain out of finding out what a PC can really do.

<p><img src="docs/readme/about-player.png" width="1000" alt="All_Aim: FACEIT level 8 with 1,747 Elo, 1,351 ranked matches, 52.2% won, 1.06 average K/D, 1.07 HLTV-style rating, 3,532 hours in CS2. Best Elo 1,987."></p>

<p><img src="docs/readme/about-style.png" width="1000" alt="More rounds with three or more kills, more MVP stars and more damage per round than most FACEIT players, and less utility damage."></p>

Some of my clips:

<p align="center">
  <a href="https://allstar.gg/clip/68747fdcc89e4fcebe12539f"><img src="docs/readme/clip-dust2.png" width="32%" alt="Clip: AK-47 ace on Dust 2"></a>
  <a href="https://allstar.gg/clip/6b24df4a1af3f5c2d281ca01"><img src="docs/readme/clip-ace.png" width="32%" alt="Clip: AK-47 ace, my most watched clip"></a>
  <a href="https://allstar.gg/clip/6988f1fa4f7c28f863ea62b2"><img src="docs/readme/clip-nuke.png" width="32%" alt="Clip: AK-47 5K on Nuke"></a>
</p>

[All clips on Allstar](https://allstar.gg/u/all_aim) · [Steam](https://steamcommunity.com/id/All_Aim) · [FACEIT](https://www.faceit.com/en/players/All_Aim) · [GitHub](https://github.com/LandanB16)

## About the pictures and numbers

The windows are the real app, run in Wine. Results and Compare show my own results. The recordings on the Graphs page and the demos are made up for the pictures. The benchmark numbers come from `dust2_results.csv` and a frame time report from December 25, 2026. Some curves were read off that report's graphs, and their cards say so. Player stats are from December 26, 2026 and will change.

Free to use under the [MIT License](LICENSE). The graphs are drawn with [ScottPlot](https://scottplot.net/) and [SkiaSharp](https://github.com/mono/SkiaSharp), demos of FACEIT are unpacked with [ZstdSharp](https://github.com/oleg-st/ZstdSharp) (all MIT License), web pages are shown with [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) (BSD License), and the font is [Geist](https://github.com/vercel/geist-font) (SIL Open Font License). Match data comes from [Leetify](https://leetify.com/), [PandaScore](https://www.pandascore.co/) and [FACEIT](https://www.faceit.com/), if you use their keys.
