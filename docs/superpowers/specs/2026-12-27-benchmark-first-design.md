# Benchmark first: design of the next version

State: approved by the owner on 28 December 2026. Second version: the first one put the demo in the middle. The owner's correction: this is a benchmark, and the demo viewer is for comfort and fun. Built as version 4.0.0 in pull request 10; not yet tried in the real CS2.

## What it is for

CS2 Benchmark answers four questions, in this order. They are from the first design of the C# app, and every release has worked on them:

1. Did my change help, or is it chance?
2. Where does it stutter, and what was slow at that moment?
3. How did the last test go?
4. Was the CPU or GPU too hot, too slow or stretching?

Watching and recording demos and the pro matches are extras. They stay complete, but they never stand in front of a benchmark, never take the first place on the screen, and nothing of them runs beside a test.

Not wanted: hidden labels, results that only look exact, anything that injects into CS2 or reads its memory, a capability that disappears without a word.

## 1. Tabs

Eight tabs become six: one for each question, then a line, then the extras.

| Tab | Answers | Made of |
|---|---|---|
| **Benchmark** | Measure now, and how did the last test go? | Test. The heavy round of a demo is chosen and found here, because it is a way to measure |
| **Compare** | Did my change help, or is it chance? | Compare with its six views, the advice, what else changed |
| **Graphs** | Where does it stutter? Was something hot, slow or stretching? | Two parts: "Frames" (Graphs) and "Heat and clocks" (all of Sensors: the table with search and limits, two values in one graph, core stretching over time). Sensors are recorded in a run of their own, so they are never drawn under the frames of a scored run |
| **Results** | Everything that was measured | Results: search, notes, rename, copy, folder |
| *Demos* (extra) | Watch, record, find pro matches | Record, "Watch in CS2", "Suggest a demo", Pro events |
| *Settings* | | Settings, in groups with a list to jump to |

**A fair comparison comes first.** The owner's own two sets of 25 December have nothing changed between them that is known, are 11 hours apart, and differ by 6.3 %. With the app's own formula the real difference is between -13.3 % and +0.6 %. A new test against an old baseline can therefore call a useless change good or bad. So:

- **Benchmark asks "What are you changing?"** and measures before and after: the baseline, then the app asks for the change, then the change. If the change needs a restart of Windows, the app goes on afterwards. The answer is the name of the test.
- **"I already made the change"** measures only once and uses the newest baseline. Its age is shown. When it is from another day or more than two hours old, or Windows, the driver or CS2 changed since, the app says that the answer is weaker.
- **The first test** says "First, measure your PC as it is", the name is "baseline", and Start is the only decision. An empty name never blocks Start.
- **Compare has the certainty in its headline**, and the range of the real change beside each value. "Worse, not certain" stands wherever that range contains no change. The rule of the verdicts stays as it is, so that it still matches the PowerShell version.
- **"Test both in turns"** is the way out of an uncertain answer: both sides again, alternating when the change can be switched on and off.

**States of Benchmark:** first start, ready, running (the disc shows the percentage, "Run 2 of 3", Stop, Log), stopped or failed (why, what was saved, that the settings were put back), finished. Compare opens by itself only when all went well and there is a pair. The log of every test stays in Results.

- **One pair of tests** is chosen for Compare and Graphs, and shown at the top of both, with a switch between Dust2 and the demo round. The two are never compared with each other. A test that is chosen in Results is the newer one of this pair.
- **One loaded demo** for Benchmark and Demos, named where it is used. Both can open another: `.dem`, `.zst`, `.gz`, `.rar`, `.zip` and `.7z`, by the dialog, by dropping a file on the window, or from the list of demos on this PC.
- **What a page needs is given on the page.** Benchmark with a round of a demo and no demo offers to open one right there. A missing program is named before Start, with the button that solves it: use the app's own, or open the download page. The empty pages start what is missing instead of only sending the user away.

**Nothing is dropped except the 0 to 100 score,** because it pretended to be a measurement. "Full buy, as in older tests" stays under Benchmark for older results.

**Easy to lose in a rebuild, so each of these is checked at the end:**
- Benchmark: both tests in one go, number of runs, warm-up run, resolution, "Full buy", a sensor run for a set that exists (from Results, and from the sentence in Compare that misses it).
- Compare: all 13 values of the overview. The most important 7 are open, the others behind "6 more values".
- Screen readers and the keyboard: names for all controls, changes that are read out, graphs that say their values, no meaning by color alone. The six colors of the sets were checked for color blindness and stay.
- Tests run in a process of their own while the window draws nothing, no demo is read and the browser is closed. Links open without administrator rights.
- A spoiled run is repeated once. Runs that were finished before a stop stay. A test that was ended from outside, a crash and a power cut are repaired at the next start, recordings of videos too.
- Compare: the range of the real change, how many runs would settle it, heat, power limit and clock as possible causes, a run that stands out, drivers of slow frames, what else changed on the PC.
- Graphs: saved views, moving and sizing of graphs, own limits, colors of the sets, pictures and export. Recording: what is not changed follows CS Demo Manager, and choices that do not fit together are named.
- Pro matches: "Get the demo" and "Open in browser" wait for the download, a package can have several demos, a match chooses its demo.
- Settings: a results folder that is in use already, a damaged file, saving and loading.

**Mistakes that go away with it:** marked parts are also lost by "Try with CS2 itself" after a failed recording and by closing the main window. "Any input stops it" is not true with the normal setting. The guide has explanations of the numbers that no page leads to. The README says that dragging zooms, but it moves.

## 2. CS2 with the overlay

**Cause.** CS2 has no launch option for Fullscreen Windowed. It is three values in `cs2_video.txt`:

| Mode | `setting.fullscreen` | `setting.coop_fullscreen` | `setting.nowindowborder` |
|---|--:|--:|--:|
| Windowed | 0 | 0 | 0 |
| Fullscreen | 1 | 0 | 0 |
| Fullscreen Windowed | 0 | 1 | 1 |

`cs2-demo watch` starts CS2 with `-windowed -noborder -width -height` and an unchanged copy of the user's file (`src/Demos/watch.go:22`, `src/Engine/DemoWatch.cs:49`). The file can still say Fullscreen, and a resolution on the command line makes CS2 start in a plain window. Nothing checks what came out of it. The overlay is placed once, on the main monitor, without looking where CS2 is.

Sources: the source code of CS Demo Manager, `video-config-file.ts` (7 November 2026: "there is no game launch parameter for that", "the resolution must be set in the config file and not through launch parameters otherwise the game starts in windowed mode"), and the Steam guide "CS2 Options Menu" (24 May 2025). Valve documents neither. Both agree; it has to be seen once in the real game.

**Design.**
1. CS2 gets a copy of the user's settings, as today, through `USRLOCALCSGO`. In the copy the three values are written, also when a line is missing, and `defaultres` and `defaultresheight` are the size of the monitor. No display option is on the command line. The user's own file is never changed; the backup and its repair after a crash stay as a second safety.
2. When the window of CS2 is there, its style and rectangle are compared with its monitor. If it does not cover it, the app says so and what to do, instead of saying nothing.
3. The overlay follows the window of CS2: its monitor, its size, its scale. It is raised again after a change of the mode and hidden when CS2 is minimized or behind another program.
4. CS2 is already open: the app asks "Close CS2 and open the demo?" and closes it the normal way. It cannot use the open one, because demos need `-insecure`.
5. "Watch in CS2" no longer needs CS Demo Manager, starts at the chosen round, and keeps marked parts when CS2 is closed.

The overlay stays a window of its own. It touches neither the process nor the memory of CS2.

## 3. Pro matches and "-unverified"

**Cause.** The app never writes this word. It comes in with the name of a file, and the app makes the label out of it: `ProFiles.Plain` turns every other character into a line, so `FURIA vs Natus Vincere (Unverified).dem` becomes `furia-vs-natus-vincere-unverified.dem`, and the list shows file names. It stays for good, because the app never confirms anything: a demo from the web view is taken in with no match (`ProPage.xaml.cs`, `NewName` calls `ProFiles.Name(demo, null)`), so it is never linked to one. Which site or browser adds the word is not known; no documentation of HLTV, FACEIT or PandaScore has it for a match.

**Design.**
- Each pro demo has a record beside the library: teams, map and score as they are *in the demo*, where it came from, state, source, reason, last and next check. The name on the screen is made of that, and not of the file name.
- States: Confirmed by a named source, Not confirmed with the reason, Being checked.
- Sources, in this order: PandaScore (own key, free plan: a finished match of the same two teams at that time; a forfeit is no match), FACEIT (own key, the number of the match), the HLTV match page from which the user downloaded it in the app, when its teams are those in the demo. HLTV is not read by the app itself, because it blocks programs.
- The file name alone never confirms anything. Other teams in the demo than in the name: not confirmed, and it says so.
- Demos that are there already are checked at the start of the app, when a key is added, and then after 1, 6 and 24 hours. A confirmed one loses "-unverified" in its file name too, and everything that points to it follows.
- Limits that are said on the page: without a key and without a match page there is nobody to ask. The free plan has no single maps, so it confirms the match, and not the score of the map.

## 4. The heaviest rounds

This belongs to the benchmark: a heavy round shows a change to the CPU better than an easy one, and it is closer to a real match than the flight over Dust2. Finding it is a preparation that is done once for a demo. Afterwards the round is measured like Dust2, as often as wanted, in 2 minutes a run.

**What is wrong today** (`UtilityScore.cs`): 75 % is the highest sum of guessed weights of grenades at one moment, 25 % is money. No frame time is in it. Players in view, gunfire and the place on the map are missing. One second counts as much as a minute. The test then measures only the round that the guess chose, so the guess is never checked.

**Measuring.** `cs2-demo rounds` opens CS2 once and plays rounds, each from three seconds before the players can move to its end. It says for each one at which tick it began and what the clock of the PC was then. The recorder writes all frames on the same clock, so every frame belongs to a tick. In the real CS2 the end of a part was 12 ms from the calculated time, which is less than one tick (`docs/parity/demos.md`).

**The steps.**
1. One round is played that does not count, until the PC is warm.
2. **All rounds once**, so that none is missed. A fixed round is played again at the start, in the middle and at the end: it shows how much the PC drifts, and that is taken out.
3. **The five heaviest twice more**, in changing order, for the exact ranking. About 40 minutes for a match with 22 rounds. Stopping keeps what is finished, and says which rounds were only measured once.
4. The CPU time of a frame (`MsCPUBusy`) counts, which leaves out waiting for the graphics card inside of the picture's output. V-Sync, the FPS limit and NVIDIA Reflex are off, and the picture is small (1280 x 720, low settings for the graphics card), because waiting elsewhere would look like work. A round in which the graphics card still was the limit gets no rank.
5. The first three seconds after each jump are left out. Each second of the demo is averaged over its passes. A second in which one pass is far above the others is taken from the others, because another program was in the way.
6. **The rank is the heaviest 10 seconds in a row.** The slowest frames and the usual frame stand beside it, but do not count: one bad moment must not count twice. A fixed length keeps a long round from winning by being long.
7. The difference between passes shows how exact it is. Rounds that are closer than that have the same rank.

**The same recipe for the test.** The round is later tested with the settings, resolution, player and CS2 version of its ranking, and the measured minute is centered on the heaviest 10 seconds. When one of them changes, the ranking is shown as old. The player is chosen before the measuring, because the view decides how many players are seen. Seconds after the player's death are marked.

**Prediction** from smokes, fires, shots and players only gives the order before anything was measured, and says "predicted". It is judged over several demos and never replaces a measurement.

**When it counts as working,** written down before the first measurement: two whole measurements on two days, with a restart in between, share 4 of the top 5, and have the same first round or one that is within the stated error. The top rounds have a higher CPU time than the last ones in a separate test. And a small known change of the CPU is seen at least as clearly in the top round as on Dust2, otherwise the page only says "the heaviest round".

**Why a round is where it is.** The three numbers are in the table. Below it is the round second by second, with the heaviest 10 seconds marked and smokes, fires and shots under it.

**Tried with made-up recordings** (12 matches of 22 rounds; this shows whether a method is steady, not what CS2 costs): the score of today is like the true load by 0.25, the average of one pass by 0.62 and repeats itself by 0.92. An earlier version of this plan took the lower of two passes and reached 0.97, but only because the made-up PC did not get warmer. The new steps are tried again with warming, changing clocks and an early stop before they are built.

## 5. Look

The sky, the clouds and the eclipse stay. The gray boxes that cover them go.

- **Ground:** content is on the night itself. Space and thin lines separate, not frames. Behind text the sky is darkened until the text has a contrast of at least 4.5 to 1.
- **Color, all from the picture:** night `#060606`, starlight `#F1F1F1` for text, moonlight `#B4BDD3` for quiet text, ember `#FF4B00` only for the one main action of a page. Crimson, ember, amber and white are the scale of load. Better and worse are moonlight blue and ember with a word beside it, and no longer neon green and red.
- **Eclipse:** the instrument. Its dark disc has the most important number: the average FPS on Benchmark, the change on Compare. Its rim is the progress of a test, as today. On Compare it burns for worse, is moonlight blue for better and pale when it is too close to call.
- **Dots:** every run is one hard dot, moonlight before and amber after. The band in the grain of the clouds is the range of the real change. All rows of a table have the same scale in percent, chosen in steps (2, 5, 10, 20, 50) and written above it.
- **Type:** Geist in 38, 20, 16, 14 and 12.5, numbers of equal width.
- **States:** hover, focus from the keyboard (two rings, light and dark), pressed, disabled with the reason, loading, empty and error are designed once and used everywhere.
- **Sizes:** 1000 x 640 to full screen, at 100, 125 and 150 %. Below 1200 the eclipse gets smaller, then the last columns go. Below 800 in height the explanations of the options fold away, Start stays at the bottom edge, and only tables scroll.

Beside a test nothing moves or draws, as today.

## Order of the work

The benchmark comes first. One commit or more for each problem, each with its tests first:

1. The tabs (1) and the look (5) of Benchmark, Compare, Graphs and Results, with measuring before and after. They touch the same files, so each page is rebuilt once.
2. The heavy rounds (4).
3. The extras: the overlay (2), the confirmed matches (3), and the look of Demos and Settings.

## Tests

- Matches: confirmed, fake, forfeit, other teams in the demo, two matches that fit, no key, no net, the old "-unverified" that corrects itself, the times of the next check.
- Ranking: the made-up recordings above as fixed tests, noise in one pass, long and short rounds, a round held back by the graphics card, a PC that gets warmer, an early stop, equal ranks, the same result from the same files.
- Overlay: the three values are written also when lines are missing, no display option on the command line, the user's file is unchanged after a normal end, a crash and a power cut; the stand-in game reads the file and opens as it says.
- All existing tests that still apply, in the four Windows jobs.

## What only the real CS2 can show

Fullscreen Windowed from both settings, the overlay above it, two real measurements of the same demo that agree, and higher CPU times in the top rounds. This needs the owner's PC.
