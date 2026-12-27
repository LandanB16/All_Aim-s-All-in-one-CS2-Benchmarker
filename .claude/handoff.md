# Handoff: CS2 Benchmark in C#, demo features and Record page (2026-12-27)

Mode: end

## Goal
Rewrite the PowerShell/WPF app "CS2 Benchmark" in C# with the theme kept at maximum quality ("like an app that came directly from Microsoft"), interactive and personal graphs, and zero impact in the background. Agents check and rate each new change from 1 to 10; under 7 it is improved.
Added later: find the player who runs their own demo and use their view, suggest the demo with the most performance drop, find the moment with the most utility at once and score it against the other rounds and the buys of T and CT, optionally ask Leetify, and record a demo with the own cfg settings apart from the benchmark.

## Where things stand
- Everything is committed and pushed on `claude/pensive-pascal-l1bfgk`. There is no pull request and no release; the GitHub release is still the PowerShell version.
- Written: all pages (Test, Results, Graphs, Compare, Sensors, Record, Settings), the "Suggest a demo" dialog, the utility score, the owner of a demo, the Leetify key in Settings, video recording through CS Demo Manager. The open points of the third scoring are fixed.
- Windows run 52058141346 (commit `2fabdde`): "PowerShell version", "Whole runs with stand-in programs" and "Window and graphs" are green. **"Calculations and engine" is red** because of one test, `ParityTests.All_numbers_are_those_of_the_PowerShell_version` (`src/Tests/Windows/ParityTests.cs:33`):
  - Expected (PowerShell, `lib/BenchDemo.psm1:53`): `  You did not play in this demo, so it is seen from the view of <name>`
  - Actual (`src/Core/DemoRound.cs:92`, changed in `45600f1`): `  Seen from the view of <name>`
- Not tested with the real programs: recording a video with CS Demo Manager, and a real Leetify key (without one the API answers 401). Both were only tested with stand-ins. No run with the real CS2, PresentMon, LatencyMon and HWiNFO64 has been made with the C# version.
- The demo features and the Record page have no score yet.
- The README still describes only the PowerShell version.

## Next steps
1. Make the parity test green. In `DemoRound.Describe`, write the PowerShell sentence when nobody chose the player, and keep `Seen from the view of <name>` when the user picked another player in the picker (`src/Tests/DemoTests.cs:97` expects that one). Push and check the four Windows jobs.
2. Have reviewers score the demo features, the Record page and the changed graphs (design, graphs, bugs, silent failures). Improve everything under 7. Add the scores to `docs/superpowers/scores.md`.
3. Extend the picture tests: Record page in the page list and in the "7-smallest" check that tables fit, also for the "Suggest a demo" dialog (`src/Tests/Windows/PictureTests.cs`).
4. README: new pictures in `docs/readme/` (replace step-setup, step-hands, step-results, step-compare, features-compare; add graphs, graphs-stutter, demo and record views). Text: start with `CS2 Benchmark.exe`, keep exe and `bin` together, warning about an unknown publisher, Graphs, demo score (its weights are an estimate), owner, suggestion, Leetify key and badge, Record page, how to build, licenses, PowerShell version stays with its options. Say that the graph pictures show made-up recordings while Results and Compare show real results.
5. Deliver the finished app as a zip (artifact "CS2 Benchmark" of the Windows run, or `src/App/bin/Release/layout` after `dotnet build src/App -c Release`). Tell the user: put exe and `bin` into the existing folder, one real run on their PC is still needed, no plugin or skill fitted the demo recording (searched).

## Key files
- `docs/superpowers/specs/2026-12-27-demo-utility-and-recording-design.md`: design of the demo features, with the facts about demos, CS Demo Manager and Leetify
- `docs/superpowers/specs/2026-12-27-csharp-app-design.md`, `docs/superpowers/plans/2026-12-27-csharp-app.md`, `docs/superpowers/scores.md`: design, plan and scores
- `src/Core/`: `DemoRound.cs`, `DemoMatch.cs`, `UtilityScore.cs`, `DemoOwner.cs`, `DemoDrops.cs`, `LeetifyMatch.cs`, `VideoRequest.cs`
- `src/Engine/`: `DemoLibrary.cs` (finds and reads demos), `DemoVideo.cs` (records), `Leetify.cs`
- `src/App/Pages/`: `DemoPicker.xaml(.cs)` (shared by Test and Record), `DemoViews.cs` (round table, load over time), `RecordPage.xaml(.cs)`, `GraphsPage.xaml.cs`; `src/App/Dialogs/DemosDialog.cs`
- `src/App/Graphs/GraphState.cs`, `TimeChart.cs`: limits, picked frame, mouse
- `src/Tests/Windows/`: `DemoPageTests.cs`, `DemoEngineTests.cs`, `StandIns.cs`, `GraphPageTests.cs`, `MouseTests.cs`, `ParityTests.cs`
- `.github/workflows/checks.yml`: the four Windows jobs, pictures and finished app as artifacts

## Decisions and why
- .NET Framework 4.8, WPF, ScottPlot 5: 4.8 is part of Windows 11, and ScottPlot handles about 120,000 frames per run. LiveCharts2 was ruled out for that many frames.
- The PowerShell version (`lib/`, `Run-*.ps1`, `CS2 Benchmark.cmd`) is not changed. Its calculations are the reference, and `DemoRound.Select` must stay equal to `Select-DemoRound`.
- Utility score = 75% peak against the best round of the match + 25% buys of each side against its own best. Weights: smoke 1, fire 1, HE 0.5, flash 0.3, decoy 0.1. This is an estimate.
- The suggestion ranks demos by the heaviest moment. The drop measured in own tests is shown beside it, because it exists only for demos that were tested.
- Leetify has only totals per match, nothing per round, so rounds are always read from the demo. It is asked only when the user has entered their own key; the Steam ID is sent only then. Answers stay in memory. Its rules require the badge and the "View on Leetify" link. Sources: https://api-public-docs.cs-prod.leetify.com/ and https://leetify.com/blog/leetify-api-developer-guidelines/
- Videos are made by CS Demo Manager (`csdm video --config-file`), which installs HLAE and FFmpeg itself.
- Demos are read only while the picker or the dialog is visible, at low priority, and never during a test.
- A click on a stutter shows its ring at once and opens the details after the double-click time, so a double-click near the edge works.
- The stutter limit is automatic (5 ms, or 2.5 times the usual frame time when that is longer) until the user sets one.

## Open questions and gotchas
- Pushing cancels a Windows run that is still going.
- `ParityTests` needs Windows PowerShell, so it runs only in the Windows job.
- The net8.0 tests run on Linux: `cd src/Tests && dotnet test -f net8.0`. The window tests ran here under Wine 11 with .NET 4.8 (`/opt/wine48`, SDK in `/opt/dotnet`, scripts `b.sh`, `wtest.sh`, `shoot.sh`, `ci.sh` in the session's scratchpad). A new container has none of that; the Windows jobs run the same tests.
- Window tests that run beside each other in Wine can disturb each other. When one fails, run its class alone before looking for a bug.
- The reviewer agents of this session cannot be resumed from a new one.
- The setup of these cloud sessions says: work on this branch only, and open a pull request only when the user asks. The user has asked for neither a pull request nor a release.

## Compaction instructions
None (ended for a fresh session).

## Kickoff prompt
Read .claude/handoff.md first, then docs/superpowers/scores.md. Goal: finish the C# rewrite of CS2 Benchmark with its demo features and Record page, at maximum quality. Work on branch claude/pensive-pascal-l1bfgk. Next step: make ParityTests green by letting DemoRound.Describe (src/Core/DemoRound.cs:92) write the PowerShell sentence "You did not play in this demo, so it is seen from the view of ..." when nobody chose the player, then push and check the four Windows jobs. After that: have agents score the demo features and the Record page from 1 to 10 and improve anything under 7, update the README with new pictures, and give me the finished app as a zip. Don't change the PowerShell version, and don't redo the pages that are done.
