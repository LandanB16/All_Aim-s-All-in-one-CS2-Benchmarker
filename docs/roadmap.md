# Roadmap: own tools instead of outside programs

Goal: replace LatencyMon, HWiNFO64, PresentMon (from CapFrameX) and CS Demo Manager with our own tools at the same or better functionality, and fix real bugs. CS2 and Steam stay.

Work branch: `own-tools`. Reference build: release v3.0.1.

## Progress

| Step | State |
|---|---|
| 0. Inventory and parity checklist | done |
| 1. Bugs in the existing files | done: 20 found, 19 confirmed and fixed, 1 unproven and made safer |
| 2. LatencyMon | connected, off by default (Settings, Tools). 9 of 18 lines pass, 8 fail because LatencyMon misses events, 1 open. Reviewed: 6 findings, all fixed |
| 3. HWiNFO64 | connected, off by default. Reviewed: 12 findings, all fixed. Last parity run with CS2 open |
| 4. PresentMon | `cs2-frames` built from Intel's source and connected, off by default. Same output for the same trace. Review open |
| 5. CS Demo Manager | not started |
| 6. Pull request | not started |

**Done:** inventory, licences, allowed differences, bug fixes, first version of `cs2-latency`.
**Passing:** net8.0 104 of 104, net48 without window 176 of 177.
**Failing:** `EngineTests.The_settings_belong_to_the_account_that_is_signed_in` fails on the reference PC, also in the unchanged code: it reads the real Steam login.
**Next:** playback of demos without a plugin, a second CS2 run for the last sensor and latency lines, review of tools 3 and 4.

## Bugs fixed in the existing files

Each has a test that failed before the fix, unless noted.

| Bug | Effect |
|---|---|
| Copy of the CS2 video settings deleted while CS2 could still open or close | own resolution lost |
| Plugin of CS Demo Manager not checked after a demo test that went well, or after a crash and a quick restart | CS2 stays changed |
| "Full buy" could choose a part that ends after the demo | the test always failed after 5 minutes |
| CS2 version read before Steam updates the game | wrong version saved with the runs |
| Driver version of the wrong graphics chip | wrong driver saved with the runs |
| Clicks on a laptop's touchpad ignored | a disturbed run counted |
| Steam name with a `}` | another account taken for the user |
| Advice "Keep this change" although the FPS got worse | wrong advice |
| Headline "is faster" without a clear FPS value | wrong headline |
| LatencyMon reports with a decimal comma not read | no DPC values on many PCs |
| Realtek sound driver called a network adapter | wrong device named |
| Choice made while a demo is read is replaced | another part measured |
| Click that closes a list on Compare opens Graphs; changing the view replaces the chosen sets | choice lost |
| Settings of the Record page, window size and "maximized" not kept; frame details not updated | choice lost, old numbers |
| Release 3.0.1 called itself 2.0.0 | now 3.0.2, has to match the next tag |
| Two tests could start the real CS2 on a PC that has everything installed | fixed; this happened once on the reference PC during this work |
| Results file not flushed to the drive before it replaces the old one | not proven, no test: only made safer |

## Rules for every comparison

- Both tools run on the same PC at the same time, over the same period. Where that is impossible, runs alternate and the line says so.
- The allowed differences below were written before the first measurement. They are not changed afterwards; a missed one is a fail.
- The original stays the default until every line that the app needs passes. A line that cannot be delivered is marked `cannot` with the reason. No number is estimated to fill a gap.
- Own kernel drivers: allowed by the owner since 2026-12-27 (the first brief said never). One is only written for a line that nothing else can deliver, and it has to load without weakening the PC. On the reference PC Secure Boot and memory integrity are on, so Windows only loads drivers that Microsoft has signed; that needs an EV certificate and a Partner Center account. Nothing has needed one so far. Anti-cheat and CS2's memory stay untouched.
- State of a line: `open`, `pass`, `fail`, `cannot`. Evidence goes to `docs/parity/`.

Reference PC: Ryzen 7 9800X3D (8 cores, SMT off), RTX 5080 (driver 621.01), ASUS TUF GAMING B850M-PLUS WIFI, Windows 11 26300. Originals: LatencyMon 7.40, HWiNFO64 8.60, CX-PresentMon 2.6.1, CS Demo Manager 3.21.1.

## 1. LatencyMon

Used by `Engine/LatencyMon.cs`, `Core/DpcReport.cs`, `Core/Advice.cs`, `ComparePage`. It is driven by clicking its toolbar, because it has no command line.

### What the app takes

| # | Item | Allowed difference | State |
|---|---|---|---|
| L1 | Start, stop and close at exact moments of a test | starts and stops within 250 ms of the request | pass |
| L2 | Measured time (`hh:mm:ss`) | 1 s | pass |
| L3 | Longest DPC routine, in µs | 5 % or 2 µs, the larger | fail, LatencyMon misses events |
| L4 | Driver of the longest DPC | same file name | fail, same reason |
| L5 | Time in DPCs, all cores, in % | 5 % of the value or 0.02 points, the larger | pass |
| L6 | Driver with the most DPC time | same file name | fail, same reason |
| L7 | Longest ISR routine, in µs | 5 % or 2 µs, the larger | fail, LatencyMon ignores message interrupts |
| L8 | DPC time per CPU, in s | 5 % or 5 ms, the larger | fail on 2 of 8 CPUs, same reason; pass against Windows |
| L9 | Hard page faults, total | 5 % or 5, the larger | pass |
| L10 | Longest interrupt to process latency, in µs | 50 % or 50 µs, the larger | fail in 1 of 3 runs |
| L11 | Text report `*-report.txt` that `DpcReport` can read, old reports included | reads both | pass |
| L12 | A picture of each of the five tabs | same content as a readable report | pass, as text and tables instead of pictures |

### What a user of the original would also miss

| # | Item | Allowed difference | State |
|---|---|---|---|
| L13 | Every driver with DPC count, ISR count, longest and total time (the app only gets the worst one today) | count and total 5 %, for drivers with 100 or more DPCs | fail; pass against the counter of Windows (24 of 24) |
| L14 | Hard page faults per process | 5 % or 5 | open, LatencyMon shows it only as a picture |
| L15 | ISR time per CPU | 5 % or 5 ms | fail on CPU 2, ignored interrupts; pass against Windows |
| L16 | Interrupt to DPC latency | 50 % or 50 µs | pass |
| L17 | A verdict in words, and the PC's basic data (Windows, CPU, clock) | present | pass |
| L18 | Live values while it measures | present | pass |

Better than the original: a command line, no clicking, no kernel driver, all drivers named, all events counted, and the time of each long routine on the clock of the frame recordings.

Evidence: [parity/latency.md](parity/latency.md). The failed lines are right in ours and wrong in LatencyMon, shown with two counters of Windows. LatencyMon stays the default, because switching changes the numbers: results from both cannot be compared, and the app says so. That decision is the owner's.

## 2. HWiNFO64

Used by `Engine/HwInfo.cs`, `Core/HwLog.cs`, `Core/HwSummary.cs`, `Core/CoreSpeed.cs`, `SensorsPage`, `ComparePage`. The free version has no command line, so its buttons are pressed and its settings are swapped during a test.

### What the app takes

| # | Item | Allowed difference | State |
|---|---|---|---|
| H1 | A log line every 250 ms, for at least 95 % of the measured part | median 250 ± 15 ms | open |
| H2 | `hwinfo-full.csv`, `hwinfo.csv`, `hwinfo-summary.csv` in the format `HwLog` reads | reads both | open |
| H3 | Core Clocks (avg) | 1 % | open |
| H4 | Total CPU Usage | 3 points | open |
| H5 | CPU (Tctl/Tdie) | 1.5 °C | open |
| H6 | CPU Package Power | 3 % | open |
| H7 | GPU Clock | 1 % | open |
| H8 | GPU Core Load | 3 points | open |
| H9 | GPU Temperature | 1 °C | open |
| H10 | GPU Power | 3 % | open |
| H11 | Core N Usage, each core (picks the free core for interrupts) | 3 points | open |
| H12 | Core N Clock, each core | 1 % | open |
| H13 | Core N Effective Clock, each thread (core stretching) | 2 % | open |
| H14 | Core N C0 Residency, each thread (core stretching) | 3 points | open |
| H15 | Core stretching verdict from H12 to H14 | 1 point, same verdict | open |
| H16 | Every other value, shown on the Sensors page with device, unit, lowest, average, highest and a graph | listed one by one in `docs/parity/sensors.md` | open |

Averages over the same 60 s or more are compared.

### What a user of the original would also miss

| # | Item | Allowed difference | State |
|---|---|---|---|
| H17 | Voltages, fans and temperatures of the board | temperatures 2 °C, fans 5 %, voltages 2 % | open |
| H18 | Memory temperature and use | 1 °C, 1 % | open |
| H19 | Drives: temperature, use, read and write rate | 2 °C, 10 % | open |
| H20 | GPU memory temperature, hot spot, fans, limits | 2 °C, 5 % | open |
| H21 | Network rates, Windows hardware errors (WHEA) | 10 %, same count | open |

Better than the original: a command line, no settings to swap, no window. CPU time used while logging must not be higher than the original's.

## 3. PresentMon (CX-PresentMon 2.6.1 from CapFrameX)

Used by `Engine/Recorder.cs`, `Core/FrameLog.cs`, `Core/FrameStats.cs`, `Core/RunData.cs`.

### What the app takes

| # | Item | Allowed difference | State |
|---|---|---|---|
| P1 | All presented frames of `cs2.exe` | 99.9 % of the frames in both files | pass (132,436 of 132,436) |
| P2 | `CPUStartQPCTimeInMs` | 0.001 ms, matched frame by frame | pass on the same trace; live 99.84 % |
| P3 | `MsBetweenPresents` | 0.001 ms for 99.9 % of the frames | pass on the same trace; live 99.61 % |
| P4 | `MsCPUBusy`, `MsGPUBusy` | 0.01 ms for 99.9 % of the frames | pass on the same trace; live 99.85 % |
| P5 | `MsPCLatency` | 0.01 ms for 99.9 % of the frames | pass |
| P6 | `SwapChainAddress`, `PresentMode` | same text for 99.9 % of the frames | pass |
| P7 | All 20 numbers of `FrameStats` | same after rounding, 0.1 % at most | 19 of 20 pass; GPU-bound share 35.0 and 34.9 % |
| P8 | Switches the app uses: `--process_name`, `--output_file`, `--session_name`, `--stop_existing_session`, `--terminate_existing_session`, `--terminate_on_proc_exit`, `--no_console_stats`, `--track_pc_latency`, `--qpc_time_ms` | same behaviour | pass |
| P9 | Complete file after a stop, and a message about lost events | present | pass |

### What a user of the original would also miss

| # | Item | Allowed difference | State |
|---|---|---|---|
| P10 | The other columns and switches of PresentMon 2.6.1 | same list | pass |
| P11 | Reading an `.etl` file | same rows | pass, identical files |

## 4. CS Demo Manager

Used by `Engine/DemoManager.cs`, `DemoLibrary.cs`, `DemoTest.cs`, `DemoVideo.cs`, `Core/DemoMatch.cs`, `DemoRound.cs`.

### What the app takes

| # | Item | Allowed difference | State |
|---|---|---|---|
| D1 | Demo data: `game`, `mapName`, `tickrate`, `tickCount`, `type`, `clientName`, `players` (`name`, `userId`), `rounds` (`number`, `freezeTimeEndTick`, `endTick`, `teamASide`, equipment value and economy type of both teams), `kills`, `playerEconomies`, `shots`, `damages`, `playersBuy`, `playersFlashed`, `smokesStart`, `heGrenadesExplode`, `flashbangsExplode`, `decoysStart`, `grenadeProjectilesDestroy` | `DemoMatch` identical for every demo tried | open |
| D2 | Round, tick and player chosen by `DemoRound` | identical | open |
| D3 | Reading at low priority, and stopping | present | open |
| D4 | Time to read a demo | not longer than 1.2 times | open |
| D5 | Play from a tick (`watch --tick`) with `-insecure` | starts within 1 s of demo time of the same tick | open |
| D6 | Follow a player (`--focus-player`, `spec_mode`, `spec_player`) | same player during the measured part | open |
| D7 | Commands at ticks (`--exec "tick:command"`), used to quit | within 2 ticks | open |
| D8 | Playback in fullscreen at the user's resolution | same size | open |
| D9 | Exit code and message when the game has closed | present | open |
| D10 | Clean up: `gameinfo.gi` and the plugin folder as before, also after a stop or a crash | byte for byte | open |
| D11 | No database needed to follow a player (`analyze` is only there for that) | not needed | open |
| D12 | Score of a demo run with ours against the original | 3 % average FPS, alternating runs | open |

### What a user of the original would also miss

| # | Item | Allowed difference | State |
|---|---|---|---|
| D13 | Video recording (`csdm video` with HLAE and FFmpeg), used by the Record page. Not part of this goal: it stays with CS Demo Manager | unchanged | open |
| D14 | Its match database, statistics and 2D viewer. The app never uses them | not planned | open |

## Licences

| Component | Licence | Use |
|---|---|---|
| LatencyMon 7.40 Home Edition | proprietary, personal use, no reverse engineering | only run beside ours to compare |
| HWiNFO64 8.60 | proprietary, free for personal use | only run beside ours to compare |
| LibreHardwareMonitorLib | MPL-2.0 | library of tool 2, unchanged; notice and source link kept |
| PawnIO driver 2.2.0 | GPL-2.0 with exceptions, signed | used by LibreHardwareMonitor, installed by the user, not shipped |
| PresentMon (Intel, `main` at 9f01bdf, the base of CapFrameX's build) | MIT, with NVIDIA headers (MIT) | source of tool 3 in `src/Frames`, unchanged except for a stand-in for its log library |
| HidSharp | Apache-2.0 | comes with LibreHardwareMonitor |
| DiskInfoToolkit, RAMSPDToolkit-NDD, BlackSharp.Core | MPL-2.0 | come with LibreHardwareMonitor |
| PawnIO modules inside LibreHardwareMonitorLib | LGPL-2.1 | unchanged, source linked in the notice |
| cs-demo-manager, cs-demo-analyzer, demoinfocs-golang | MIT | source of tool 4 |

Build tools added on the PC: .NET SDK 10 (MIT), Go 1.27 (BSD-3-Clause). Visual C++ could not be installed: a policy on the PC blocks WebView2, which its installer needs. The recorder is built by GitHub instead.

## Choices made on the way (all can be undone)

- The source was cloned to `Desktop\CS2-Benchmarker-source`. The installed app in `Desktop\CS2-Benchmark-v3.0.1` is not touched.
- Each tool is a program of its own with a command line, so it can be used and compared without the window.
- The PowerShell version (`lib/`, `Run-*.ps1`) stays as it is: it is the reference of `ParityTests`.
