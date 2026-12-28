# Handoff: CS2 Benchmark 4.0.0, benchmark first (2026-12-28)

Mode: end

## Goal
The next version of the owner's CS2 benchmark app: tabs that make sense on first opening, CS2 in Fullscreen Windowed under the overlay, "-unverified" pro matches corrected by a real source, heavy rounds ranked by measured CPU time, a deliberately designed look, and full control of every recording setting on the page. "This is a benchmarking app first and foremost, the demo viewer is a quality of life and fun function."

## Where things stand
- Everything is built and pushed on `claude/confident-bell-3t0aby`, pull request https://github.com/LandanB16/All_Aim-s-All-in-one-CS2-Benchmarker/pull/10. Not merged, not released.
- Commit c5746e8: all GitHub checks passed in both runs (404 + 581 tests in the "Calculations and engine" job, plus the window jobs). Later commits only change this file and a status line in the design doc.
- Everything was tested only with stand-ins for CS2 and the other programs. The real CS2, a real recording, and real answers of PandaScore, FACEIT and HLTV were never tried.
- The owner has test steps for their PC (overlay, pro matches, recording, before/after, heavy rounds twice) and a build: artifact "CS2 Benchmark" of https://github.com/LandanB16/All_Aim-s-All-in-one-CS2-Benchmarker/actions/runs/52215772187, until 2027-01-27. No results from the owner yet.

## Next steps
1. Ask for or read the owner's results from the real CS2 and fix what they show. The overlay test counts most.
2. If the rare loading problem (below) shows again in a GitHub run, read the steps in the failure message and fix the cause.
3. Merge and release (tag `v4.0.0`) only when the owner says so.

## Key files
- `docs/superpowers/specs/2026-12-27-benchmark-first-design.md`, `docs/superpowers/plans/2026-12-28-benchmark-first.md`: approved design and plan. `docs/rounds.md`: how rounds are measured and what is not known
- `src/App/Pages/TestPage.xaml(.cs)`: Benchmark page, `StartTests`, `RunTests`, `MeasureRounds`, `Play`
- `src/Core/Turns.cs`, `SetOptions.cs`, `MoreRuns.cs`, `PairAnswer.cs`: before/after, measuring a set again as it was, the answer
- `src/Core/RoundRanking.cs`, `RoundLoad.cs`, `RoundFacts.cs`, `src/Engine/RoundTest.cs`, `src/App/Parts/HeavyRounds.cs`: heavy rounds
- `src/Engine/ProRecords.cs`, `src/App/Shell/ProChecks.cs`: confirming pro matches
- `src/Engine/DemoWatch.cs`, `GameFollower`, `src/Demos/watch.go`: Fullscreen Windowed and overlay
- `src/App/Pages/RecordPage.xaml(.cs)`, `RecordSettings.xaml(.cs)`: recording
- `src/App/Pages/DemoPicker.xaml.cs`, `AppModel.OpenDemo`: one open demo for all pages
- `src/App/Theme/Colors.xaml`, `Controls.xaml`: the look

## Decisions and why
- Fullscreen Windowed is set only in the copy of the settings that CS2 gets through `USRLOCALCSGO`, because CS2 has no launch option for it. No injection and no reading of memory, because of VAC.
- A match is confirmed only by PandaScore, FACEIT, or the HLTV page it was downloaded from in the app. The file name never counts.
- Rank = CPU time of a frame in the heaviest 10 seconds in a row; standout rounds are played again. With made-up matches two rankings agree at 0.98 on average, 0.92 at worst.
- The beginning of the measured part is fixed when a test begins, so that ranking the rounds does not move it.
- A wrong video setting stops only the recording, not watching. Marked parts are saved in the settings.
- Orange (`Fire`, `Glow`, `Coal`) is only for the main action and the eclipse; a test checks the XAML.
- Gone on purpose: the 0-100 grenade score, colors equal to the PowerShell version, sensor-only sets as first choice in Compare. Not built: several players in one video, a weapon filter, typed start and end ticks, fixed cameras.

## Open questions and gotchas
- Rare and not explained: twice on GitHub a test waited 10 s in vain for the demo of the last test after the start (`DemoPageTests.The_next_demo_test_measures...`, `ProCheckTests.An_old_demo_is_confirmed...`). Not reproduced in 15 + 12 local repeats. Guess: no free thread in the pool of the test process. `DemoPicker.Steps` now names each step in the message.
- Pushing cancels a Windows run that is still going. The same commit runs twice (push and pull request).
- Never skip tests, never merge without the owner, at most 10 agents in a workflow. The PowerShell version (`lib/`, `Run-*.ps1`) stays unchanged.
- A new container has no Wine, .NET SDK or Go set-up; the GitHub jobs run all tests. Under Wine some tests fail that pass on Windows (PandaScore, web view, unpacking .rar, "Jürgen").
- Long code lines: a `//` in the middle of one swallows the code behind it. That happened once.
- The app runs as administrator, so files can only be dropped on it through `WM_DROPFILES` (`src/App/Shell/FileDrop.cs`).
- The unpushed local branches `wip/*` hold only work that is already in the branch.

## Compaction instructions
None (ended for a fresh session).

## Kickoff prompt
Read .claude/handoff.md first, then docs/superpowers/specs/2026-12-27-benchmark-first-design.md. Goal: get version 4.0.0 of CS2 Benchmark working in the real CS2. It is built and pushed on branch claude/confident-bell-3t0aby (pull request 10) with green GitHub checks, but was only tested with stand-ins. Next step: go through my test results from my PC, which I add below, starting with the overlay in Fullscreen Windowed, and fix the causes of what went wrong. Don't redo the design or the pages, don't change the PowerShell version, don't weaken the pro match check, and don't merge or release until I say so.
