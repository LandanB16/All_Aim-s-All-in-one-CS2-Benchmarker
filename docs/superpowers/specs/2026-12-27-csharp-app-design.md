# CS2 Benchmark in C#: design

## What was asked for

- The PowerShell app rewritten in C#, with the same theme, drawn at the highest quality. It should feel like it came from Microsoft or another large software publisher.
- Graphs that are very interactive and that each person can set up for themselves.
- Every change checked and scored by agents from 1 to 10. Under 7 it is improved until it is not.
- Checked code, and no effect on the PC while the app is in the background.

**Why:** the numbers are only worth something if the tool itself costs nothing, and people only use them if they can see in seconds what a change did.

## Who uses it, and what they come to find out

One player on their own PC, a few times a week, usually right after changing a setting.

1. Did my change help, or is it chance? (Compare)
2. Where does it stutter, and what was slow at that moment? (Graphs)
3. How did the last test go? (Test, Results)
4. Was the CPU or GPU too hot, too slow or stretching? (Sensors, Compare)

## Approaches

| | Trade-off |
|---|---|
| **A. All of it in C#, the PowerShell version stays beside it (chosen)** | One program and the least background work. The recording of CS2 cannot be tried here, so the old version stays until the new one has proved itself on the real PC |
| B. C# window, PowerShell keeps running the tests | Less risk, but two languages stay, and PowerShell itself takes CPU time and memory during a test |
| C. A web interface in a desktop shell | Easy graphs, but a browser of 200 MB or more running beside the game is the opposite of no impact |

Chosen without asking again, because the rewrite, the theme and the graph library were already settled in the conversation.

## Fixed decisions

- **.NET Framework 4.8**, WPF, C#. It is part of Windows 11, so nothing has to be installed.
- **ScottPlot 5** draws the graphs (MIT). Everything around it (tooltips, inspector, panels) is our own, in the theme.
- **The same files.** `results.csv`, `dust2_results.csv` and the folder of each test keep their names, columns and format. Both versions can read each other's results in the same folder.
- **The same colors.** All values of `lib/BenchTheme.psm1` move over unchanged. The sky and the eclipse keep their shapes.
- **The PowerShell version is not touched.** Its calculations are the reference: on Windows, the checks run both versions on the same recordings and compare every number.

## What the user sees

One window with its own title bar on the night sky, a navigation on the left, and five pages plus settings.

```
┌──────────────────────────────────────────────────────────┐
│ ◉ CS2 Benchmark                                  –  ▢  ✕ │
├───────────┬──────────────────────────────────────────────┤
│ Test      │                                              │
│ Results   │        the page, on black cards              │
│ Graphs    │                                              │
│ Compare   │                                              │
│ Sensors   │                                              │
│           │                                              │
│ Settings  │                                              │
└───────────┴──────────────────────────────────────────────┘
```

- **Test:** the settings on the left, the eclipse and the newest result on the right. As before.
- **Results:** every run in a table. A run opens in Graphs.
- **Graphs:** see below.
- **Compare:** as before, with the same six views. A bar opens the runs behind it.
- **Sensors:** the HWiNFO64 values, with a graph you can move and zoom.
- **Settings:** animated sky on or off, reset the graphs, open the folder.

### Graphs

Runs are picked in one row above everything. Every panel shows the same runs, and every time axis moves together.

| Panel | Answers |
|---|---|
| Frame time | Where does it stutter? |
| FPS over time | How does the speed change along the way? |
| CPU and GPU time | What was the limit? |
| Latency | When did it react late? |
| Spread | How often does each frame time happen? |
| Percentiles | How bad are the slowest frames? |
| Averages | Which set is faster? Average, 1% low, 0.1% low |
| Slowest frames | A list. A click goes there |

Interactive: turn the wheel to zoom, drag to move, hold Shift and drag to zoom into a part, double-click to see everything. A line follows the mouse in every time panel and shows the exact values of every run. A click on a stutter opens its details: frame time, CPU, GPU, latency, how much longer than usual, and what most likely was the limit.

Personal: which panels and numbers are shown, their order (by dragging), their width and height, a color for each set, an FPS target and a stutter limit, and saved views with a name. All of it is kept in `cs2-benchmark-settings.json` next to the results.

A recording also holds the loading time, so only the measured part is shown. New tests save where it begins and ends. For older ones it is found again: for Dust2 from the start frame and the number of frames in the results, for demos by counting back from the end. If it cannot be found for certain, the graph says so.

## No impact in the background

- During a test the window is hidden, its sky has no clock, nothing is drawn, and no timer runs. It wakes up only when the test writes a line or when input arrives.
- The test runs in its own process, without WPF loaded.
- Both processes ask Windows for its efficiency mode, and give back memory they do not need before CS2 starts.
- Stopping is a Windows event instead of a file that has to be looked at again and again.
- When another program is in front, the sky stands still, as before.
- This is measured, not claimed: the checks fail if the hidden window uses CPU time or plans to draw a frame.

## Errors

- Each cleanup step runs even if the one before it failed, and says so in the log.
- Settings of other programs (HWiNFO64, CS Demo Manager, CS2 video) are copied before they are changed, and repaired at the next start if a test was interrupted. The copies are in the same places as before, so each version can repair what the other one left behind.
- No error is swallowed. What cannot be done is named in plain words.

## Not part of this

- A light theme, other games, an installer, code signing. Windows may therefore warn about an unknown publisher at the first start.
- Changes to how anything is measured.

## What cannot be checked here

CS2, PresentMon, LatencyMon and HWiNFO64 do not run on a build machine. That part is a careful port, is reviewed for it, and is tested against stand-in programs. It needs one real run on the owner's PC before the PowerShell version can go. The owner made that run on December 27, 2026, and reported that all of it works.
