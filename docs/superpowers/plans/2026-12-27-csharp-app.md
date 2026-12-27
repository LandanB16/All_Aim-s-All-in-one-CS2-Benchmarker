# CS2 Benchmark in C#: implementation plan

**Goal:** One C# program that replaces the PowerShell window and scripts, with interactive graphs and no work in the background.

**Architecture:** `Core` has everything that only calculates and knows nothing of Windows. `Engine` controls Windows and other programs. `App` is the WPF window; started with `--engine` it runs a test without loading WPF. `Tests` checks all three, and compares the numbers with the PowerShell version on Windows.

**Tech stack:** .NET Framework 4.8, WPF, C# 12, ScottPlot 5, xUnit.

**Spec:** [2026-12-27-csharp-app-design.md](../specs/2026-12-27-csharp-app-design.md)

## Global constraints

- `lib/`, `Run-*.ps1` and `CS2 Benchmark.cmd` are not changed.
- Files keep their names, columns and format: `results.csv`, `dust2_results.csv`, `<label>/run1.csv`, `dust2_<label>/run1.csv`, `hwinfo-summary.csv`, `*latencymon-report.txt`, `apps-to-bring-back.json`, `hwinfo-backup`.
- Colors only come from `Theme/Colors.xaml`. Text has a contrast of at least 4.5, marks at least 3.
- No animation repeats. No timer runs while a test runs.
- No `catch` without a message, unless the comment says why nothing is lost.

## Review focus

1. A recording from the old version, without a saved measured part: the same part is found, or the graph says that it is not certain.
2. A test that is interrupted at any moment: settings and apps come back, also after a crash.
3. A PC that writes numbers with a comma, and names with spaces.
4. A results file that is open in Excel, damaged, or from an older version with fewer columns.
5. No results at all, one run only, and a label whose folder was deleted.

## Tasks

Each one ends with green checks and a score from 1 to 10 by an agent that did not write it. Under 7 it is improved and scored again.

- [ ] **1. Core.** (Scored 7. Open again: `ParityTests` fails on Windows because of one changed sentence in `DemoRound.Describe`.) `FrameLog`, `FrameStats`, `CsvTable`, `ResultFile`, `Comparison`, `Advice`, `HwLog`, `HwSummary`, `CoreSpeed`, `DpcReport`, `BenchPlan`, `DemoRound`, `ConsoleLog`, `InputCounter`, `Json`, `MeasuredPart`, `RunCatalog`, `GraphMath`, `AppSettings`. Tests: every calculation of `Test-Bench.ps1` with the same expected values, plus a comparison of both versions on Windows.
- [x] **2. Engine.** `Recorder`, `LatencyMon`, `HwInfo`, `GameWatch`, `Dust2Test`, `DemoTest`, `StopSignal`, `RawInput`, `AppFinder`, `AppCloser`, `AppRestorer`, `Efficiency`. Tests: settings come back after a normal end and after a crash, apps to close, stop events, a whole run against stand-in programs.
- [x] **3. Theme and window.** Colors, controls, `NightSky`, title bar, navigation, pages Test, Results, Compare, Sensors, Settings, dialogs. Tests: contrast, layouts load, eclipse, sky stops. Pictures at 100 % and 150 %.
- [x] **4. Graphs.** `GraphPage`, `GraphPanel`, the panels, tooltip, inspector, colors, limits, drag and drop, saved views.
- [x] **5. Background.** Efficiency mode, memory, no timers. Measured on Windows: CPU time and planned frames of the hidden window.
- [ ] **Demos and recording** (added later, see `docs/superpowers/specs/2026-12-27-demo-utility-and-recording-design.md`). Written and tested with stand-ins. Open: a score by the reviewers, one real recording, one real Leetify key.
- [ ] **6. Finish.** README, workflow that builds the download, whole-branch review.
