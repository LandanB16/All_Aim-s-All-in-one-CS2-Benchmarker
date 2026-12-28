# Scorecard

Every feature has ten small questions of 10 points each: yes 10, partly 5, no 0. The score is their sum, from 0 to 100. The goal is 95 for each.

- **Not verified** counts 0 points. It needs a real PC, a real key or other hardware, and nobody has seen it work yet.
- "Tests" means the checks that run on GitHub's Windows PC with stand-ins for CS2 and the other programs. They do not show that the real programs still behave the same.
- A question stays the same in later rounds, so that the scores can be compared. A new question is written down as new.
- The scores from 1 to 10 of the steps of the C# version are in [superpowers/scores.md](superpowers/scores.md).

## Scores (December 27, 2026)

Scored on top of release 3.0.2.

| Feature | Start | Round 1 | Round 2 | Round 3 | Round 4 | Round 5 | Round 6 | Round 7 | Round 8 | Round 9 | Not verified |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| Settings page | 60 | 60 | 60 | 60 | 70 | 70 | 95 | 95 | 95 | 95 |  |
| Core stretching | 65 | 65 | 65 | 65 | 65 | 75 | 75 | 75 | 75 | 75 | 10 |
| Demo test | 65 | 65 | 65 | 65 | 65 | 65 | 65 | 75 | 75 | 75 | 10 |
| Sensor run | 65 | 65 | 65 | 65 | 65 | 65 | 65 | 65 | 65 | 65 | 20 |
| Compare | 55 | 70 | 70 | 70 | 80 | 80 | 80 | 90 | 90 | 90 |  |
| Latency run (DPC) | 70 | 70 | 70 | 70 | 70 | 70 | 70 | 80 | 100 | 100 |  |
| Leetify | 70 | 70 | 70 | 70 | 70 | 70 | 70 | 70 | 70 | 70 | 10 |
| Sensors page | 55 | 55 | 70 | 70 | 70 | 90 | 90 | 90 | 90 | 90 |  |
| Session profile (settings that are only on during a test) | 0 | 0 | 70 | 70 | 70 | 70 | 70 | 70 | 70 | 70 | 10 |
| Advice | 65 | 75 | 75 | 75 | 75 | 75 | 75 | 95 | 95 | 95 |  |
| Dust2 test | 55 | 65 | 65 | 75 | 75 | 75 | 75 | 75 | 75 | 75 | 10 |
| Hands-off guard and stopping | 75 | 75 | 75 | 75 | 75 | 75 | 85 | 85 | 85 | 85 | 10 |
| Install, update and version | 60 | 60 | 75 | 75 | 75 | 75 | 75 | 75 | 75 | 75 | 10 |
| What else changed | 10 | 75 | 75 | 75 | 75 | 75 | 75 | 80 | 80 | 80 | 10 |
| Demo list and hardest round | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 |  |
| Look and accessibility | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 |  |
| Record a video | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 80 | 90 |  |
| Background apps | 65 | 65 | 65 | 85 | 85 | 85 | 85 | 85 | 85 | 85 | 10 |
| Frame recording and numbers | 85 | 85 | 85 | 85 | 85 | 85 | 85 | 85 | 85 | 95 |  |
| Graphs | 90 | 90 | 90 | 90 | 90 | 90 | 90 | 90 | 90 | 90 |  |
| Results page | 50 | 70 | 70 | 90 | 95 | 95 | 95 | 95 | 95 | 95 |  |
| Putting settings back | 95 | 95 | 95 | 95 | 95 | 95 | 95 | 95 | 95 | 95 |  |
| **Average** | **63** | **69** | **73** | **76** | **77** | **78** | **80** | **82** | **83** | **84** | |

**Round 1:** the setup of the PC is saved and compared, chance is explained, odd runs are named, results can be copied.
**Round 2:** a power plan only during tests, the Sensors page begins with the important values, a button that looks for a new version.
**Round 3:** hiding apps is off until it is chosen and the choice is remembered, a warm-up run for Dust2, notes and a search on the Results page.
**Round 4:** sets can be renamed, a comparison can be copied as text, Settings shows which programs are missing.
**Round 5:** core stretching over time, two sensors in one graph, values near their limit are marked.
**Round 6:** the results can be in another folder, settings can be taken to another PC, how much input stops a test can be chosen, a sound at the end.
**Round 7:** Compare gives the range of the real change and how many runs would settle it, looks for the reason of a loss in the sensor log, marks tiny changes, and judges once more without a run that stands out. Our own demo player and latency monitor are on from the first start.
**Round 8:** a long driver routine is shown with the frame that it held up, and up to three latency runs are averaged. Every tool has a switch in Settings.
**Round 9:** a recording says how long it still takes, the change from frame to frame is measured, and a published release gets its files by itself.
**Asked for by the owner in round 4:** CS2 always runs without a limit of the FPS, every recording option is in the app, recordings of CS2 itself are made in pieces, and every setting has a question mark. None of the ten questions of a feature asks for these, so they add no points. On a real PC, nobody has seen yet that `fps_max -1` removes the limit, or that the pieces are joined without a gap.
**Next, lowest first:** the demo test, the sensor run, several latency runs, answers of Leetify, comparing two setups in mixed order.

## Drivers

The owner allows own drivers and changed settings of existing ones, when the original is kept and the default comes back after the session.

- **No own kernel driver for now.** Windows only loads one that Microsoft has signed. A test-signed one needs [Secure Boot off](https://learn.microsoft.com/windows-hardware/drivers/install/the-testsigning-boot-configuration-option), and [FACEIT's anti-cheat asks for Secure Boot](https://support.faceit.com/hc/en-us/articles/23117181142556), so it could keep the owner from playing. No feature needs one.
- **A changed driver file is out** for the same reason: a change breaks its signature.
- **Settings of the installed driver are fine** and can be put back. NVIDIA has [an interface for the profile of a game](https://docs.nvidia.com/nvapi/group__drsapi.html). That is the next part of the session profile. It needs a test on the owner's PC first.

## Dust2 test: 75

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Does every run show the same scene for the same time? | yes | 10 | Three real runs within 0.4% average FPS (README) |
| Is the slow start frame of the map kept out of the score and reported? | yes | 10 | `MeasuredPart.StartFrame`, tests |
| Is a run repeated when another window takes over or CS2 freezes? | yes | 10 | `WithRetry`, whole-run tests |
| Is a wrong resolution refused? | yes | 10 | Whole-run test |
| Is a recording with missing frames named? | yes | 10 | `CheckLost`, whole-run test |
| Is the length long enough for a steady 0.1% low? | partly | 5 | 110 s; three real runs differ by 1.6% |
| Can the order of two setups be mixed, so that slow drift of the PC does not look like a change? | no | 0 | Missing. The README shows 6.3% between a morning and an evening set |
| Is a warm-up run offered, so that run 1 is not colder than the others? | yes | 10 | A switch under "More options", off at first, tests |
| Is the user told when one run does not fit to the others? | yes | 10 | `RunCheck` |
| Does it work on other PCs than the owner's (Intel, AMD graphics)? | not verified | 0 | Not tested |

## Demo test: 70

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Is exactly the same part measured each time? | yes | 10 | Counted back from a fixed tick, tests |
| Is the hardest moment of the demo found? | partly | 5 | It is measured now and no guess any more. Steady with made-up matches (docs/rounds.md), not yet tried in the real CS2 |
| Does it show the user's own view? | yes | 10 | Owner search, tests |
| Does it say when another part than last time is chosen? | yes | 10 | `ShowLastUsed`, tests |
| Is a demo that CS2 cannot play refused with a way out? | yes | 10 | `PathProblem`, tests |
| Is CS2 clean afterwards (plugin, settings)? | yes | 10 | Whole-run tests, owner's test with the real CS2 |
| Are runs repeatable enough to see 2%? | yes | 10 | `cs2-demo`, which is on from the first start, differs by 0.2% (docs/parity). CS Demo Manager differs by 21% |
| Is it measured with the user's own graphics settings? | no | 0 | No: 4x MSAA of CS Demo Manager, only without its `fps_max` 400 now. Waits for the owner's decision |
| Is the load of each grenade measured and not guessed? | partly | 5 | An estimate, and the app says so |
| Can `cs2-demo` be stopped in the real CS2? | not verified | 0 | Only tested with stand-ins |

## Frame recording and numbers: 95

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Are averages and lows calculated like CapFrameX? | yes | 10 | Known recording, parity tests |
| Are all frames there, or is a loss named? | yes | 10 | 132,436 of 132,436 frames; `Lost` |
| Is the measured part saved, so that it can be found again? | yes | 10 | `run-part.json`, tests |
| Is the PC latency measured? | yes | 10 | `--track_pc_latency`, parity |
| Are CPU and GPU time split? | yes | 10 | `MsCPUBusy`, `MsGPUBusy` |
| Is stutter counted relative to the usual frame time too? | yes | 10 | `SlowPercent` |
| Do numbers read the same on a PC with decimal commas? | yes | 10 | Tests |
| Can a long recording be read without running out of memory? | yes | 10 | Test across buffer ends, 120,000 frames per run |
| Can the recorder work without another program? | partly | 5 | `cs2-frames` is ready, but off by default |
| Is smoothness measured beyond single slow frames (change from frame to frame)? | yes | 10 | `ChangeMs`, in Compare under "CPU and frame pacing". Tests. Older sets do not have it |

## Results page: 95

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Is every scored run in the table, newest first? | yes | 10 | Picture, tests |
| Can it be sorted by every number? | yes | 10 | `Tables.Column` |
| Are the averages of each set drawn? | yes | 10 | Picture |
| Do rows open in the graphs, also with the keyboard? | yes | 10 | Tests |
| Does it stay fast with a long history? | yes | 10 | Virtualized, test |
| Can the numbers be taken to a spreadsheet? | yes | 10 | Copy |
| Is a run that stands out pointed at? | yes | 10 | A line above the averages |
| Can a set be renamed or removed? | partly | 5 | Renamed: yes, with a button. Removed: only by hand |
| Can a note be written to a set (what was changed)? | yes | 10 | `note.txt` in the folder of the set, tests |
| Can the history be searched? | yes | 10 | In names and notes, tests |

## Compare: 90

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Does it say in one line whether it got better? | yes | 10 | `Headline`, tests |
| Is chance kept apart from a change? | yes | 10 | Overlap of the runs, "Too close to call" |
| Does it say how reliable "better" is with this number of runs? | yes | 10 | 3 runs each are wrong for 1 value in 10 |
| Does it warn when a single run decides the answer? | yes | 10 | Names the run, and says what the answer would be without it, tests |
| Are six views there, from FPS to sensors? | yes | 10 | Tests |
| Are better and worse readable without color? | yes | 10 | Words, bars and an edge line |
| Does a click show the frames behind a number? | yes | 10 | Tests |
| Are differences too small to feel marked as such? | yes | 10 | Under 2% it says "Better, but tiny", tests. The 2% are a rule of thumb |
| Can more than two sets be compared at once? | no | 0 | Only in Graphs |
| Can the comparison be shared (picture or text)? | yes | 10 | Copy, as text for a chat, tests |

## What else changed: 80

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Are driver, CS2 and map versions compared? | yes | 10 | `Conditions`, tests |
| Are the CS2 video settings compared? | yes | 10 | `pc.json` |
| Is `fps_max` compared? | yes | 10 | It is -1 in every new run, and the results say so. Older runs show "not recorded" |
| Are power plan and power mode compared? | yes | 10 | New |
| Are Windows build, Game Mode and GPU scheduling compared? | yes | 10 | New |
| Are CPU, memory speed and BIOS compared? | yes | 10 | New |
| Can older sets without this data still be compared? | yes | 10 | Yes, and Compare says which set has none, tests |
| Is nothing saved that says who the user is? | yes | 10 | Test looks for the names of the user and the PC |
| Are settings of the graphics driver compared (NVIDIA profile)? | no | 0 | Missing |
| Are all values read right on a real PC? | not verified | 0 | Needs one run on the owner's PC |

## Advice: 95

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Does it name what else changed first? | yes | 10 | Tests |
| Does it tell CPU from GPU limits? | yes | 10 | `Advice.ForScores` |
| Is every advice followed by something to do? | yes | 10 | `Suggestion.Todo` |
| Is a loss never called good? | yes | 10 | Tests |
| Is it short (three at most)? | yes | 10 | `Most` |
| Does it make sense when the difference is what the user changed on purpose? | yes | 10 | New text |
| Does it name the device behind a driver? | yes | 10 | `DeviceOf`, tests |
| Does it use the sensor log to explain a loss (heat, power limit)? | partly | 5 | Heat, power limit or a lower clock that was not there before (`Causes`, tests). Never seen with a real loss |
| Does it say how many more runs would settle a close result? | yes | 10 | `Certainty`, tests. It also gives the range of the real change |
| Is it right for AMD graphics too? | yes | 10 | Reflex and Anti-Lag 2 are both named, the rest fits both |

## Graphs: 90

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Can every frame be seen and zoomed to? | yes | 10 | Tests |
| Are stutters marked, with their cause? | yes | 10 | Inspector, tests |
| Can six runs lie over each other? | yes | 10 | Tests |
| Can graphs be arranged and saved as views? | yes | 10 | Tests |
| Does it work with mouse and keyboard? | yes | 10 | Mouse tests |
| Can a graph be saved as a picture? | yes | 10 | `GraphPanel` |
| Is a stutter never lost between pixels? | yes | 10 | Test |
| Does a damaged recording not stop the others? | yes | 10 | Test |
| Is the summary of the graph in words for a screen reader? | yes | 10 | `Chart.Peer` |
| Can the same moment of two runs be read side by side as a difference? | no | 0 | Missing |

## Sensors page: 90

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Are all logged values listed with lowest, average and highest? | yes | 10 | Picture |
| Can one search in them? | yes | 10 | Yes |
| Is each value drawn over time? | yes | 10 | Yes |
| Does it say which program to run when it is empty? | yes | 10 | Test |
| Do the important values come first? | yes | 10 | Clocks, temperature, power and load |
| Are values that are too high marked? | yes | 10 | `SensorLimits`: a "!" and the reason, tests. The limits are typical ones, not those of the very part |
| Can two values be laid over each other? | yes | 10 | "Also show", tests |
| Can a value be seen on the clock of the frames? | no | 0 | Missing |
| Is the name of the test shown as the user wrote it? | yes | 10 | `driver 591.86 (Dust2)` |
| Is a damaged log handled? | yes | 10 | Yes, the message names it |

## Latency run (DPC): 100

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Are the longest and the total DPC time measured? | yes | 10 | Parity with the real CS2 |
| Is it kept away from the scored runs? | yes | 10 | A run of its own |
| Is a report that is too short not compared? | yes | 10 | Tests |
| Are results of two programs never mixed? | yes | 10 | Tests |
| Is the driver named? | yes | 10 | Tests |
| Is the free core for interrupts suggested? | yes | 10 | Tests |
| Are all events counted? | yes | 10 | `cs2-latency`, which is on from the first start. LatencyMon misses about half |
| Does it work without clicking another program's buttons? | yes | 10 | With `cs2-latency`, which is on from the first start |
| Is a long DPC shown at the frame it delayed? | yes | 10 | In words: driver, moment, length of that frame and the usual one. Only with `cs2-latency`. Tests |
| Are several runs averaged? | yes | 10 | Up to three, chosen in Settings. The highest value is told too. Tests |

## Sensor run: 65

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Does it log every 250 ms for 95% of the part? | yes | 10 | Parity H1 |
| Do temperature, power and clocks match HWiNFO64? | yes | 10 | Parity |
| Are the user's HWiNFO64 settings put back, also after a crash? | yes | 10 | Tests |
| Is a log with a hole refused? | yes | 10 | Test |
| Is it kept away from the scored runs? | yes | 10 | A run of its own |
| Is it repeated when the logger ends? | yes | 10 | Tests |
| Does it work without another program? | partly | 5 | `cs2-sensors`, off by default, needs the driver PawnIO |
| Does usage match within 3 points on all cores? | no | 0 | Fails on 5 of 8 cores (parity H11). Ours is what Windows counts, and only a real PC can show what HWiNFO64 does differently |
| Is it right on an Intel CPU? | not verified | 0 | Not tested |
| Is it right on an AMD graphics card? | not verified | 0 | Not tested |

## Core stretching: 75

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Is sleep of the core taken out? | yes | 10 | Tests |
| Is there a clear limit (97%)? | yes | 10 | `Advice` |
| Does one set alone already say something? | yes | 10 | `Alone` |
| Is it never judged between two programs? | yes | 10 | Test |
| Does it say when the log cannot answer? | yes | 10 | Yes |
| Is the view explained on the page? | yes | 10 | Note |
| Is it shown over time? | yes | 10 | A line for each core on the Sensors page, tests |
| Is chance taken into account? | no | 0 | One run each |
| Do both programs agree? | partly | 5 | Same verdict, but 7 of 8 cores differ by over 1 point |
| Is it right on a CPU with two kinds of cores? | not verified | 0 | Only made-up logs |

## Background apps: 85

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Does the user choose what is closed? | yes | 10 | Dialog |
| Do anti-cheat, drivers and Steam stay open? | yes | 10 | `AppFinder`, tests |
| Does everything come back, also after a crash? | yes | 10 | Tests |
| Is an app with a window never forced to close by its tick? | yes | 10 | `Close` |
| Is unsaved work safe with the normal settings? | yes | 10 | "Hide" is off until it is chosen. Without it no app with a window is ended by force |
| Do apps start again without administrator rights? | yes | 10 | `UserStart` |
| Is the choice remembered? | yes | 10 | For each app, tests |
| Does it show what costs the most? | partly | 5 | Only memory, not CPU time |
| Is the user warned in the dialog? | yes | 10 | Yes |
| Do Store apps come back on a real PC? | not verified | 0 | Not in the test plan of the owner |

## Hands-off guard and stopping: 85

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Does any key stop the test? | yes | 10 | Tests |
| Is one movement forgiven, and said? | yes | 10 | Tests |
| Does input made by a program not count? | yes | 10 | Test |
| Does a touchpad count? | yes | 10 | Test |
| Can a test be stopped at any moment and leave nothing? | yes | 10 | Tests |
| Are finished runs kept? | yes | 10 | Yes |
| Does closing the window ask first? | yes | 10 | Test |
| Is there a way to know how long it still takes? | partly | 5 | Only before the start and as a share, hidden during the test |
| Is there a sound or a message at the end? | yes | 10 | A sound of Windows, another one after a problem. A switch in Settings |
| Does a real mouse and keyboard stop it in CS2? | not verified | 0 | Known limit in the README |

## Putting settings back: 95

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Do CS2's video settings come back after a crash? | yes | 10 | Tests |
| Is a copy never replaced by a changed file? | yes | 10 | Tests |
| Is a power cut survived? | yes | 10 | Flushed files, tests |
| Do read-only files work? | yes | 10 | `SafeFile` |
| Is the plugin of CS Demo Manager removed? | yes | 10 | Tests, owner's PC |
| Does every failed step say where the copy is? | yes | 10 | `Safely` |
| Is nothing put back while a test runs? | yes | 10 | Test |
| Is a test that was ended from outside noticed? | yes | 10 | Test |
| Do changes of the user made much later stay? | yes | 10 | `IsNewer` |
| Does it work without opening the app again? | partly | 5 | No, a crash is repaired at the next start |

## Demo list and hardest round: 80

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Are all demos found and read once? | yes | 10 | Tests |
| Is the heaviest one first, with the reason? | yes | 10 | Tests |
| Can the user choose another round? | yes | 10 | Tests |
| Does it say why a round was not taken? | yes | 10 | Tests |
| Are damaged and misplaced demos named? | yes | 10 | Tests |
| Does reading never disturb a test? | yes | 10 | Low priority, paused |
| Are buys of both sides counted? | yes | 10 | Tests |
| Is the user found among the players? | yes | 10 | Tests |
| Are the weights of the grenades measured? | no | 0 | Estimate |
| Does it learn from the FPS of demos that were tested? | no | 0 | Shown beside it, but not used |

## Record a video: 90

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Are the user's own crosshair and HUD used? | yes | 10 | Tests, owner's PC |
| Can a round, all kills or the match be recorded? | yes | 10 | Tests |
| Is every state explained with a next step? | yes | 10 | Pictures |
| Is a failed video never called ready? | yes | 10 | Test |
| Is there a second recorder when the first fails? | yes | 10 | Tests |
| Is the free space checked? | yes | 10 | `Problems` |
| Is a finished video never lost? | yes | 10 | Test |
| Is it clean afterwards? | yes | 10 | Tests |
| Does it work without CS Demo Manager? | no | 0 | No |
| Does it say how long it still takes while CS2 records? | yes | 10 | From the second video of the same kind on, going by the last one (`RecordingPace`). Tests |

## Leetify: 70

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Is it off without a key? | yes | 10 | Yes |
| Is the key encrypted? | yes | 10 | `Leetify.Hide` |
| Is a wrong key noticed at once? | yes | 10 | Yes |
| Is every refusal explained? | yes | 10 | Test |
| Are the badge and the link there? | yes | 10 | Picture |
| Can the key be removed? | yes | 10 | Yes |
| Is the user told what is sent? | yes | 10 | Settings, README |
| Is there more than one fact from it? | no | 0 | Only the match with the most grenades |
| Are answers kept between two starts? | no | 0 | On purpose: Leetify wants copies to be gone after 8 hours, and an app that is closed cannot delete a file |
| Does it work with a real key? | not verified | 0 | Never tested |

## Settings page: 95

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Does every switch explain itself? | yes | 10 | Picture |
| Is a missing program explained? | yes | 10 | Test |
| Are settings saved safely, also when damaged? | yes | 10 | Tests |
| Can the motion be switched off? | yes | 10 | Yes |
| Can the colors be reset? | yes | 10 | Yes |
| Can the folder be opened? | yes | 10 | Yes |
| Can the folder of the results be moved? | partly | 5 | Copied and checked in tests. The app starting again by itself has not been seen yet |
| Can the limits of input (one movement) be set? | yes | 10 | Four choices, tests |
| Can settings be taken to another PC? | yes | 10 | A file without keys and folders, tests |
| Does it show the state of all needed programs? | yes | 10 | A list with a button for each missing one, tests |

## Look and accessibility: 80

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Is the style the same on every page? | yes | 10 | Test, pictures |
| Is text readable (contrast)? | yes | 10 | Test |
| Does it use no processor time while hidden? | yes | 10 | 0 ms in 5 s |
| Does everything have a name for screen readers? | yes | 10 | `AutomationProperties` |
| Is it sharp on every screen scale? | yes | 10 | Test |
| Does it obey Windows' switch for animations? | yes | 10 | Test |
| Does the smallest window still work? | yes | 10 | Pictures |
| Is every page reachable by keyboard (Ctrl+1 to 7)? | yes | 10 | `MainWindow` |
| Is there a light theme or support for high contrast? | no | 0 | Missing |
| Are other languages possible? | no | 0 | English only |

## Install, update and version: 75

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Is it one folder without an installer? | yes | 10 | Zip |
| Does the app name its real version? | yes | 10 | Fixed in release 3.0.2 |
| Does it say when there is a newer version? | yes | 10 | A button in Settings |
| Is it signed? | no | 0 | No, SmartScreen warns. Needs a certificate that costs money |
| Is it built and tested on Windows for each change? | yes | 10 | Six jobs |
| Are results of the older version taken over? | yes | 10 | Yes |
| Is the README enough to start? | yes | 10 | Step by step, with pictures |
| Does a tag make the release with the right zip name? | not verified | 0 | A published release gets its files by itself, and a wrong version is refused. No release has been made with it yet |
| Are licences included? | yes | 10 | `licenses` |
| Is it usable without four other programs? | partly | 5 | With our own ones. Two of them are on from the first start, CapFrameX is still needed |

## Session profile (settings that are only on during a test): 70

| Question | Answer | Points | Evidence |
|---|---|--:|---|
| Can a power plan be used only during a test? | not verified | 0 | A switch in Settings. The switching itself has only run against a stand-in |
| Can a driver setting (NVIDIA profile of CS2) be used only during a test? | no | 0 | Missing |
| Is the original saved before anything changes? | yes | 10 | `power-plan.json`, tests |
| Does the default come back after a crash? | yes | 10 | At the next start, tests |
| Does the result say which profile was on? | yes | 10 | `pc.json` names the plan, Compare too |
| Can two profiles be compared in one go? | no | 0 | Missing |
| Is it off until the user wants it? | yes | 10 | Test |
| Does it work without administrator tricks? | yes | 10 | The documented functions of Windows |
| Does it stay away from the game, its files and drivers? | yes | 10 | Only the power plan of Windows changes |
| Is it tested with stand-ins? | yes | 10 | Whole runs, stopped runs, a crash |
