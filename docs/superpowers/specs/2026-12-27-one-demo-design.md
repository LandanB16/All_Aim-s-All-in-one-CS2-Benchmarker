# One demo, five tabs, measured rounds: design of the next version

State: waiting for the owner's approval. Nothing of this is built.

## What it is for

The app has to make sense to somebody who opens it for the first time, and look deliberately designed. A demo is opened once and is then there on every page. The heaviest rounds are measured, not guessed. A pro match is only called confirmed when a real source confirmed it.

Not wanted: hidden labels, results that only look exact, anything that injects into CS2 or reads its memory, a capability that disappears without a word.

## 1. Tabs

Eight tabs become five. The order is that of the work.

| New | Answers | Made of |
|---|---|---|
| Benchmark | How fast is this PC now? | Test, without the choice of a demo file |
| Demo | What is in this demo, and which rounds are heavy? | the picker of Test and Record, "Suggest a demo", the rounds and players of Pro events, all of Record, "Watch in CS2" |
| Pro matches | Which matches are there, and how do I get their demo? | Pro events, without its own list of rounds |
| Results | Did my change help? | Results, Compare, Graphs and Sensors as four views of one selection |
| Settings | | Settings, in groups with a list to jump to |

**The loaded demo.** `AppModel` has one `LoadedDemo`: file, what was read from it, player, round, whether it is confirmed. The line at the top of the window shows it on every page, with "Open another demo". Opening takes `.dem`, `.zst`, `.gz`, `.rar`, `.zip` and `.7z`, by the dialog, by dropping a file anywhere on the window, from the last ones used, or from the list of demos on this PC. The last demo comes back at the next start.

**What a page needs is given on the page.** Benchmark with "A round of my demo" and no demo shows the same control to open one. Results without a result starts the first benchmark itself. A missing program is named before Start, with the button that solves it: use the app's own, or open the download page.

**One selection in Results.** The sets that are chosen under Runs are the ones in Compare, Graphs and Sensors.

**Nothing is dropped.** Moved or renamed: "Hardest round" by grenades becomes the measured ranking; "Full buy, as in older tests" stays under Benchmark, because older results need it. "Add file" becomes "Open another demo". The 0 to 100 score goes away, because it pretended to be a measurement.

**Easy to lose in a rebuild, so each of these is checked at the end:**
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

**What is wrong today** (`UtilityScore.cs`): 75 % is the highest sum of guessed weights of grenades at one moment, 25 % is money. No frame time is in it. Players in view, gunfire and the place on the map are missing. One second counts as much as a minute. The test then measures only the round that the guess chose, so the guess is never checked.

**Measuring.** `cs2-demo rounds` opens CS2 once and plays every round, from three seconds before the players can move to its end. It says for each one at which tick it began and what the clock of the PC was then. The recorder writes all frames on the same clock, so every frame belongs to a tick. In the real CS2 the end of a part was 12 ms from the calculated time, which is less than one tick (`docs/parity/demos.md`). There are two passes, the second in reverse order, so that a warmer PC does not count against the last rounds.

**What counts.** The CPU time of a frame (`MsCPUBusy`), which leaves out waiting for the graphics card. V-Sync, the FPS limit and NVIDIA Reflex are off in the copy of the settings, because their waiting would look like work. The graphics settings are the user's own, and the page says so. The demo benchmark is different: it uses those of CS Demo Manager when there are some, so that old results still fit, and today it does not say it. It will.

**The steps.**
1. The first three seconds after each jump are left out: loading, shaders, particles that begin again.
2. Each second of demo time gets two numbers: the usual frame (median by time) and the slow frames (95th percentile by time).
3. For each second the lower value of the two passes counts. The same second has the same work both times, and another program can only add to it.
4. Load = 60 % the heaviest 10 seconds in a row + 30 % the five seconds with the slowest frames + 10 % the usual frame of the round. All in ms. Fixed lengths keep a long round from winning by being long.
5. The difference between the passes shows how exact it is. Rounds that are closer than that have the same rank.
6. A round in which the graphics card was the limit for more than a quarter of the time is marked, with the offer to measure it again at a lower resolution.

**How long.** A match with 22 rounds of about 70 s: roughly 55 minutes for two passes. "Quick" measures the 8 rounds that are predicted to be the heaviest and 4 others, about 30 minutes. Stopping keeps what is finished.

**Prediction.** Before a measurement there is an order, and it says "predicted". It is learned on this PC from measured seconds: smokes, fires, explosions, shots, players alive, players in view, the place on the map. Each round is predicted by a model that has not seen it, and compared with its measurement. The page shows how well that worked. Below 0.5 it is not used.

**Why a round is where it is.** The three numbers are in the table. Below it is the round second by second, with the heaviest 10 seconds marked and smokes, fires and shots under it.

**Tried with made-up recordings** (12 matches of 22 rounds; this shows whether the method is steady, not what CS2 costs):

| Ranking | Like the true load | Two runs alike |
|---|--:|--:|
| today | 0.25 | |
| average, one pass | 0.62 | 0.92 |
| new, one pass | 0.69 | 0.53 |
| new, two passes | 0.97 | 0.96 |

## 5. Look

The sky, the clouds and the eclipse stay. The gray boxes that cover them go.

- **Ground:** content is on the night itself. Space and thin lines separate, not frames. Behind text the sky is darkened until the text has a contrast of at least 4.5 to 1.
- **Color, all from the picture:** night `#060606`, starlight `#F1F1F1` for text, moonlight `#B4BDD3` for quiet text, ember `#FF4B00` only for the one main action of a page. Crimson, ember, amber and white are the scale of load. Better and worse are moonlight blue and ember with a word beside it, and no longer neon green and red.
- **Eclipse:** the instrument. Its dark disc has the most important number, its rim is the progress of a test.
- **Dots:** load is drawn with the same dots as the clouds.
- **Type:** Geist in 38, 20, 16, 14 and 12.5, numbers of equal width.
- **States:** hover, focus from the keyboard (two rings, light and dark), pressed, disabled with the reason, loading, empty and error are designed once and used everywhere.
- **Sizes:** 1000 x 640 to full screen, at 100, 125 and 150 %. Below 1200 the eclipse gets smaller, then the last columns go.

Beside a test nothing moves or draws, as today.

## Order of the work

One commit or more for each problem, each with its tests first: 3 (confirmed matches), 2 (overlay), 4 (rounds), 1 (tabs), 5 (look). 1 and 5 touch the same files, so the pages are rebuilt once, already in the new look.

## Tests

- Matches: confirmed, fake, forfeit, other teams in the demo, two matches that fit, no key, no net, the old "-unverified" that corrects itself, the times of the next check.
- Ranking: the made-up recordings above as fixed tests, noise in one pass, long and short rounds, a round held back by the graphics card, equal ranks, the same result from the same files.
- Overlay: the three values are written also when lines are missing, no display option on the command line, the user's file is unchanged after a normal end, a crash and a power cut; the stand-in game reads the file and opens as it says.
- All existing tests that still apply, in the four Windows jobs.

## What only the real CS2 can show

Fullscreen Windowed from both settings, the overlay above it, two real measurements of the same demo that agree, and higher CPU times in the top rounds. This needs the owner's PC.
