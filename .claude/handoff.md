# Handoff: CS2 Benchmark in C#, demo features and Record page (2026-12-27)

Mode: end

## Goal
Rewrite the PowerShell/WPF app "CS2 Benchmark" in C# with the theme kept at maximum quality ("like an app that came directly from Microsoft"), interactive and personal graphs, and zero impact in the background. Agents check and rate each new change from 1 to 10; under 7 it is improved.
Added later: find the player who runs their own demo and use their view, suggest the demo with the most performance drop, find the moment with the most utility at once and score it against the other rounds and the buys of T and CT, optionally ask Leetify, and record a demo with the own cfg settings apart from the benchmark.

## Where things stand
- Everything is committed and pushed on `claude/pensive-pascal-l1bfgk`, and pull request https://github.com/LandanB16/All_Aim-s-All-in-one-CS2-Benchmarker/pull/4 is open. There is no release of the C# version; the GitHub release is still the PowerShell version.
- All pages, the "Suggest a demo" dialog, the utility score, the owner of a demo, Leetify and the video recording are written, tested and scored (`docs/superpowers/scores.md`). The four Windows jobs are green, the parity test with the PowerShell version included.
- The README describes the C# app, with pictures of it in `docs/readme/`.
- The finished app is the artifact "CS2 Benchmark" of the Windows run, and was given to the user as a zip.
- Not tested with the real programs: a benchmark with the real CS2, PresentMon, LatencyMon and HWiNFO64, a video with CS Demo Manager (both recorders), and a real Leetify key. All of it was only tested with stand-ins.

## Next steps
1. One real run on the user's PC: Dust2 and a demo with one scored run each, the LatencyMon and HWiNFO64 runs, a video of one round with HLAE and one with "CS2 itself". Look afterwards whether CS2's own settings are as before, `gameinfo.gi` has no line `Game\tcsgo/csdm`, and the camera of the demo test is on the right player from the beginning.
2. Fix what this run shows. Most likely: the names in `cs2_user_convars_0_slot0.vcfg`, the timing when CS2 closes, and the graphics settings of the demo test (CS Demo Manager starts CS2 with settings of its own).
3. When it works: merge the pull request and publish a release with the zip, because the download link of the README leads to the releases. Both only when the user asks for it.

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
- Utility score = 75% peak against the best round of the match + 25% buys of each side against its own best. Weights: smoke 1, fire 1, HE 0.5, flash 0.3, decoy 0.1. This is an estimate. The automatic choice prefers a nearly as hard round that the player sees longer, and says why.
- The plugin that CS Demo Manager puts into CS2 is removed after every recording, because a CS2 with a changed `gameinfo.gi` is not one to play online with.
- The suggestion ranks demos by the heaviest moment. The drop measured in own tests is shown beside it, because it exists only for demos that were tested.
- Leetify has only totals per match, nothing per round, so rounds are always read from the demo. It is asked only when the user has entered their own key; the Steam ID is sent only then. Answers stay in memory. Its rules require the badge and the "View on Leetify" link. Sources: https://api-public-docs.cs-prod.leetify.com/ and https://leetify.com/blog/leetify-api-developer-guidelines/
- Videos are made by CS Demo Manager (`csdm video --config-file`), which installs HLAE and FFmpeg itself.
- Demos are read only while the picker or the dialog is visible, at low priority, and never during a test.
- A click on a stutter shows its ring at once and opens the details after the double-click time, so a double-click near the edge works.
- The stutter limit is automatic (5 ms, or 2.5 times the usual frame time when that is longer) until the user sets one.

## Open questions and gotchas
- Pushing cancels a Windows run that is still going.
- `DemoRound.Describe` has to write the same sentences as `lib/BenchDemo.psm1`. `ParityTests` needs Windows PowerShell, so it runs only in the Windows job.
- The net8.0 tests run on Linux: `cd src/Tests && dotnet test -f net8.0`. The window tests ran here under Wine 11 with .NET 4.8 (`/opt/wine48`, SDK in `/opt/dotnet`, scripts in the session's scratchpad). A new container has none of that; the Windows jobs run the same tests.
- Window tests that run beside each other in Wine can disturb each other. When one fails, run its class alone before looking for a bug.
- The reviewer agents of this session cannot be resumed from a new one.
- The pictures of the README are made by `ReadmePictures.cs` and `DemoPageTests.cs` when `CS2BENCH_README` names a folder. Results and Compare need the user's own results in `CS2BENCH_RESULTS`.

## Compaction instructions
None (ended for a fresh session).

## Kickoff prompt
Read .claude/handoff.md first, then docs/superpowers/scores.md. The C# rewrite of CS2 Benchmark is finished on branch claude/pensive-pascal-l1bfgk, but was only tested with stand-ins. I made a real run on my PC and tell you below what happened. Fix what went wrong, keep the four Windows jobs green, and don't change the PowerShell version.
