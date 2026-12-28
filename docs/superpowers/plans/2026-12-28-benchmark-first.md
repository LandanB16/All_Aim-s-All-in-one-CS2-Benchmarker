# Benchmark first: implementation plan

**Goal:** the app of the approved design: six tabs that follow the questions of a benchmark, measuring before and after a change, measured heavy rounds, CS2 in Fullscreen Windowed under the overlay, pro matches that are confirmed by a real source, and one look made of the night sky.

**Architecture:** decisions are pure logic in `src/Core` with fast tests. `src/Engine` measures in a process of its own. `src/App` only shows and asks. Four parts of the engine are built side by side, then the pages on top of them.

**Stack:** C# 12, WPF, .NET Framework 4.8 (Core also net8.0 for the tests), Go for `cs2-demo`, xUnit. No new packages.

**Spec:** `docs/superpowers/specs/2026-12-27-benchmark-first-design.md`

## Constraints for every task

- Nothing injects into CS2 or reads its memory.
- `lib/` and `Run-*.ps1` (PowerShell version) stay as they are.
- No capability goes away without being named in the report. Only the 0 to 100 score goes.
- Nothing is called verified, measured or certain that is not. A guess is called a guess.
- Anything of the user that is changed is backed up first, put back after a normal end, and repaired at the next start after a crash.
- Text in simple English, no exclamation marks, no em dash. Old settings, results and demos keep working.
- Test first. Each part is a commit of its own.

## Review focus

1. A restart or a crash between "before" and "after": the app goes on where it was, and never measures the change as the baseline.
2. Old results with one run, without a date or without columns: Compare says what is missing, no crash, no "certain".
3. A video file of CS2 with missing or doubled lines, or read-only: the copy gets the mode, the user's file keeps every byte.
4. PandaScore has two matches of the same teams on one day, or none, or cannot be reached: not confirmed, with the reason, asked again later.
5. A ranking that was stopped, or a CS2 update since: said on the page, never shown as a full, current ranking.

## Files

| Part | New | Changed |
|---|---|---|
| 1 Before and after | `Core/Turns.cs`, `Core/PairAnswer.cs` | `BenchPlan`, `Dust2Test`, `DemoTest`, `BenchTest`, `ResultFile`, `AppSettings` |
| 2 Heavy rounds | `Core/RoundLoad.cs`, `Core/RoundRanking.cs`, `Core/RoundForecast.cs`, `Engine/RoundTest.cs`, `Demos/rounds.go` | `DemoRound`, `DemoTest`, `BenchPlan`, `EngineMain`, removes the score of `UtilityScore` |
| 3 Overlay | `Core/DisplayMode.cs`, `Engine/GameWindow.cs` | `watch.go`, `DemoWatch`, `App/Dialogs/Overlay`, `WatchWindow` |
| 4 Matches | `Core/ProMatchCheck.cs`, `Engine/ProRecords.cs` | `ProDemos`, `ProEvents`, `ProPage` (only its list) |
| 5 Look and window | `App/Theme/*`, `App/Parts/*` (Eclipse, RunDots, Answer, Steps) | all pages, `MainWindow` |

## Task 1: before and after (Core and Engine)

Produces:
- `EngineRequest.Append` and `BenchOptions.Append` (bool, default false): the runs are added to a set that exists. They are numbered after its last run, and `run{n}.csv` follows. Sensor and latency files that are there are not touched. Without it a used name stays a problem.
- `sealed record Turns { string Before; string After; int Rounds; int Runs; int Done; string Started; BenchOptions Options; }` with `int Steps` (2 * Rounds), `bool NextIsAfter`, `string NextLabel`, `bool Finished`, `BenchOptions NextOptions` (sensors and driver delays only in the last step of each side, `Append` from the second time on), `Turns Next()`, `double SecondsLeft(string root)`, `Json.Map ToMap()`, `static Turns? From(Json.Map?)`, `static Turns Begin(BenchOptions options, IEnumerable<string> usedLabels, int rounds)`. The new test has the name the user gave, the one before it `"{name} before"`, with a number when that is used.
- `AppSettings.Turns` (nullable): saved after each step, so that a restart of Windows keeps it.
- `BaselineAge.Of(RunSet before, DateTime now, PcState? then, PcState? today) -> (string Age, string? Weaker)`: weaker when it is more than two hours old, from another day, or Windows, the driver or CS2 differ.
- `PairAnswer.Of(CsvTable table, string before, string after) -> PairAnswer?` with `string Headline`, `string Text`, `bool Certain`, `Tone Tone`, `double Percent`, `(double From, double To)? Range` in percent, `double? HoursApart`, `string? Explains`, `string Same`, `string NotRecorded`. Certain only when the runs are apart, both sides have at least 3, and the range has no zero. Hours apart over 2 are named as a reason for doubt, unless both sets have runs in turns.
- `ComparedValue.Range` (percent, nullable) and `ComparedValue.Certain`; `Verdict` stays as in the PowerShell version.

Tests: the owner's results of 25 December give -6.3 %, a range of -13.3 to +0.6 % and not certain; six runs in turns that are apart are certain; one run each has no range; `Turns` from its own text is equal, also in the middle; a stop leaves `Done` as it was; the second round appends; a used "before" name gets a number.

## Task 2: heavy rounds (Core, Engine, Go)

Produces:
- `cs2-demo rounds --demo F --rate R --game G --settings S --width W --height H --part from:to[:view[:player]] ... [--vconport N]`: one start of CS2, prints for each part `part I tick T clock C` when it begins and `part I end tick T clock C`, where C is the performance counter of Windows. Goes on after a jump only when the tick is reached.
- `RoundSecond(int Second, int Frames, double CpuMs, double WorstMs, double GpuMs, double GpuBound)`, `RoundPass(int Round, int Order, RoundRole Role, double At, IReadOnlyList<RoundSecond> Seconds)`, `enum RoundRole { WarmUp, Reference, First, Repeat }`.
- `RoundRanker.Rank(IReadOnlyList<RoundPass> passes, int rounds) -> IReadOnlyList<RankedRound>`; `RankedRound { int Round; int? Rank; double HeavyMs; int HeavyFrom; double WorstMs; double UsualMs; double ErrorMs; int Passes; string NoRank; IReadOnlyList<RoundSecond> Seconds; }`.
- `RoundSchedule.First(rounds)`, `RoundSchedule.Repeats(ranked)`, `RoundSchedule.Minutes(match)`.
- `RoundRecipe` (demo, its length and date, player, resolution, settings hash, CS2 version, driver) and `RoundRanking { Recipe, Measured, Finished, Rounds }` with `Load(root, demo)`, `Save(root)`, `Old(RoundRecipe now) -> string?`.
- `RoundForecast.Of(DemoMatch, player)`: an order from smokes, fires, shots and players, called predicted, with the same shape for the page.
- `BenchPlan.MakeRanking(BenchOptions, root, DemoMatch) -> PlanStep` that `TestSession` runs like any other test, with progress, stop by input and repair.
- `DemoRound.SelectUtility` takes the measured minute around the heaviest 10 seconds when there is a current ranking.

Tests (made-up recordings with fixed numbers): repeats itself at 0.95 or more between two measurements, agrees with the true load at 0.9 or more, also with a PC that warms up by 3 % and with changing clocks; noise in one pass does not move a round by more than its error; long rounds do not win by length; a round limited by the graphics card has no rank and says why; rounds within the error share a rank; an early stop keeps what is finished; the same files give the same result; the first three seconds after a jump never count.

## Task 3: CS2 under the overlay (Core, Engine, Go, overlay windows)

Produces:
- `DisplayMode.FullscreenWindowed(string videoFile, int width, int height) -> string`: `setting.fullscreen` 0, `setting.coop_fullscreen` 1, `setting.nowindowborder` 1, `setting.defaultres` and `setting.defaultresheight` the size of the monitor. A missing line is added, a doubled one is made one, everything else keeps its bytes. `DisplayMode.Of(string videoFile) -> GameDisplay`.
- `cs2-demo watch` gives CS2 no display option at all.
- `GameWindow`: `Bounds`, `Monitor`, `CoversMonitor`, `Minimized`, `InFront`, from the window alone (`GetWindowRect`, `GetWindowLong`, `MonitorFromWindow`). `BringToFront()`.
- The overlay follows `GameWindow`: monitor, size and scale, raised again after a change, hidden when CS2 is minimized or behind another program. If CS2 does not cover its monitor, it says so in one line.
- `DemoWatch.CloseGame()`: closes CS2 the normal way after the user agreed. Watching does not need CS Demo Manager, starts at the chosen round, and keeps marked parts when CS2 or the window is closed.

Tests: from windowed, fullscreen, already right, missing and doubled lines; the user's file is byte for byte the same after a normal end, a stop and a crash; no `-windowed`, `-fullscreen`, `-w` or `-h`; the stand-in game opens as the file says.

## Task 4: confirmed matches (Core, Engine, list of the page)

Produces:
- `enum MatchState { Checking, Confirmed, NotConfirmed }`, `ProRecord { string File; string TeamA, TeamB, Map; int ScoreA, ScoreB; MatchState State; string Source; string Reason; string Page; string Played; string LastCheck; string NextCheck; int Tries; }`, saved beside the library.
- `ProMatchCheck.Judge(DemoFacts facts, IReadOnlyList<SourceMatch> found, string source) -> (MatchState, string Reason)`: confirmed only when one finished, played match of the same two teams fits the time and the map and score are possible in it. A forfeit, two that fit, other teams or none are not.
- `ProMatchCheck.SameTeam(string a, string b)`: case, accents, signs, "Team", "Esports", "Gaming" and known short names. Never by a part of a word.
- `ProMatchCheck.NextTime(int tries, DateTime now)`: 1, 6, then every 24 hours.
- `ProRecords.CheckAll(CancellationToken)`: at the start of the app, after a new key, and when a check is due. A confirmed match loses "-unverified" in its file name, and settings, records and recordings that point to it follow.
- `ProRecord.Title` such as "FURIA vs Natus Vincere, Mirage, 13:9", from the demo and never from the name of the file.

Tests: confirmed, fake (real teams in the name, others in the demo), forfeit, two that fit, no key, no net, wrong map count, the old "-unverified" that corrects itself, one that stays, the times of the next check, a rename while the file is open.

## Task 5: the look and the window

The parts come first, then the shell with six tabs, then each page: Benchmark, Compare, Graphs with Heat and clocks, Results; after tasks 2 to 4 Demos and Settings. Each page is done when its tests pass and its pictures at 1000 x 640, 1320 x 880 and 1920 x 1080, at 100, 125 and 150 %, with data, empty and with an error were looked at.

## Task 6: whole app

All tests, the checklist "Easy to lose" of the spec point by point in the running app, pictures of every screen, the README and its pictures, the guide in the app, `docs/scorecard.md`.
