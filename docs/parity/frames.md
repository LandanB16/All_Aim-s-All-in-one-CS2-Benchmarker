# PresentMon of CapFrameX and cs2-frames

- 2026-12-27 06:17, both recorded the same 139 s

## The same trace, read by both

Windows gives every recording its own time stamps. Two recordings of the same frame therefore differ by some ten-thousandths of a millisecond, whichever program makes them, and single frames by more. So both programs also read one trace file (12 s, 571 frames, all providers that PresentMon uses):

| Columns | Result |
|---|---|
| the ones the app uses (`--track_pc_latency --qpc_time_ms`) | both files identical, byte for byte |
| the ones of PresentMon 1 (`--v1_metrics`) | both files identical, byte for byte |

`--help` is identical too, apart from the version in the first line. That is P2 to P5, P8, P10 and P11.

## Two recordings of the same CS2 run

The lines that failed here are single values beyond an allowed difference that was chosen before this was known. All numbers that the app shows are the same, except the GPU-bound share: 35.0 and 34.9 %.

## Result per line

| # | Item | Allowed | Against the original | Against the referee |
|---|---|---|---|---|
| P10 | Columns | same list | pass (1 of 1) |  |
| P1 | Frames in both files | 99.9 % | pass (1 of 1) |  |
| P10 | Application | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | ProcessID | 99.9 %, 0.01 | pass (1 of 1) |  |
| P6 | SwapChainAddress | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | PresentRuntime | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | SyncInterval | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | PresentFlags | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | AllowsTearing | 99.9 %, 0.01 | pass (1 of 1) |  |
| P6 | PresentMode | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsBetweenSimulationStart | 99.9 %, 0.01 | pass (1 of 1) |  |
| P3 | MsBetweenPresents | 99.9 %, 0.001 | **fail** (0 of 1) |  |
| P10 | MsBetweenDisplayChange | 99.9 %, 0.01 | **fail** (0 of 1) |  |
| P10 | MsInPresentAPI | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsRenderPresentLatency | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsUntilDisplayed | 99.9 %, 0.01 | pass (1 of 1) |  |
| P5 | MsPCLatency | 99.9 %, 0.01 | pass (1 of 1) |  |
| P2 | CPUStartQPCTimeInMs | 99.9 %, 0.001 | **fail** (0 of 1) |  |
| P10 | MsBetweenAppStart | 99.9 %, 0.01 | pass (1 of 1) |  |
| P4 | MsCPUBusy | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsCPUWait | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsGPULatency | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsGPUTime | 99.9 %, 0.01 | **fail** (0 of 1) |  |
| P4 | MsGPUBusy | 99.9 %, 0.01 | **fail** (0 of 1) |  |
| P10 | MsGPUWait | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsAnimationError | 99.9 %, 0.01 | **fail** (0 of 1) |  |
| P10 | MsFlipDelay | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsAllInputToPhotonLatency | 99.9 %, 0.01 | pass (1 of 1) |  |
| P10 | MsClickToPhotonLatency | 99.9 %, 0.01 | pass (1 of 1) |  |
| P7 | Frames | 0.1 % | pass (1 of 1) |  |
| P7 | Seconds | 0.1 % | pass (1 of 1) |  |
| P7 | AvgFps | 0.1 % | pass (1 of 1) |  |
| P7 | P1Fps | 0.1 % | pass (1 of 1) |  |
| P7 | Low1 | 0.1 % | pass (1 of 1) |  |
| P7 | Low01 | 0.1 % | pass (1 of 1) |  |
| P7 | MedianMs | 0.1 % | pass (1 of 1) |  |
| P7 | P99Ms | 0.1 % | pass (1 of 1) |  |
| P7 | LongestMs | 0.1 % | pass (1 of 1) |  |
| P7 | Over5ms | 0.1 % | pass (1 of 1) |  |
| P7 | Over8ms | 0.1 % | pass (1 of 1) |  |
| P7 | SlowPercent | 0.1 % | pass (1 of 1) |  |
| P7 | StdDevMs | 0.1 % | pass (1 of 1) |  |
| P7 | CpuBusyMs | 0.1 % | pass (1 of 1) |  |
| P7 | GpuBusyMs | 0.1 % | pass (1 of 1) |  |
| P7 | GpuBoundPercent | 0.1 % | **fail** (0 of 1) |  |
| P7 | LatencyMs | 0.1 % | pass (1 of 1) |  |
| P7 | LatencyP99Ms | 0.1 % | pass (1 of 1) |  |
| P7 | PresentMode | same | pass (1 of 1) |  |
| P7 | ModePercent | 0.1 % | pass (1 of 1) |  |

## Run 1

| # | Item | Original | Ours | Referee | Result |
|---|---|---|---|---|---|
| P10 | Columns | Application ProcessID SwapChainAddress PresentRuntime SyncInterval PresentFlags AllowsTearing PresentMode TimeInMs MsBetweenSimulationStart MsBetweenPresents MsBetweenDisplayChange MsInPresentAPI MsRenderPresentLatency MsUntilDisplayed MsPCLatency CPUStartQPCTimeInMs MsBetweenAppStart MsCPUBusy MsCPUWait MsGPULatency MsGPUTime MsGPUBusy MsGPUWait MsAnimationError AnimationTime MsFlipDelay MsAllInputToPhotonLatency MsClickToPhotonLatency | Application ProcessID SwapChainAddress PresentRuntime SyncInterval PresentFlags AllowsTearing PresentMode TimeInMs MsBetweenSimulationStart MsBetweenPresents MsBetweenDisplayChange MsInPresentAPI MsRenderPresentLatency MsUntilDisplayed MsPCLatency CPUStartQPCTimeInMs MsBetweenAppStart MsCPUBusy MsCPUWait MsGPULatency MsGPUTime MsGPUBusy MsGPUWait MsAnimationError AnimationTime MsFlipDelay MsAllInputToPhotonLatency MsClickToPhotonLatency |  | pass |
| P1 | Frames in both files | 132436 | 132436, 99.995 % found again |  | pass |
| P10 | Application |  | 100.000 % the same |  | pass |
| P10 | ProcessID |  | 100.000 % the same |  | pass |
| P6 | SwapChainAddress |  | 100.000 % the same |  | pass |
| P10 | PresentRuntime |  | 100.000 % the same |  | pass |
| P10 | SyncInterval |  | 100.000 % the same |  | pass |
| P10 | PresentFlags |  | 100.000 % the same |  | pass |
| P10 | AllowsTearing |  | 100.000 % the same |  | pass |
| P6 | PresentMode |  | 100.000 % the same |  | pass |
| P10 | MsBetweenSimulationStart |  | 99.982 % the same, largest difference 0.026 |  | pass |
| P3 | MsBetweenPresents |  | 99.613 % the same, largest difference 0.032 |  | fail |
| P10 | MsBetweenDisplayChange |  | 99.857 % the same, largest difference 0.089 |  | fail |
| P10 | MsInPresentAPI |  | 99.990 % the same, largest difference 0.036 |  | pass |
| P10 | MsRenderPresentLatency |  | 99.923 % the same, largest difference 0.088 |  | pass |
| P10 | MsUntilDisplayed |  | 99.923 % the same, largest difference 0.088 |  | pass |
| P5 | MsPCLatency |  | 99.918 % the same, largest difference 0.088 |  | pass |
| P2 | CPUStartQPCTimeInMs |  | 99.841 % the same, largest difference 0.009 |  | fail |
| P10 | MsBetweenAppStart |  | 99.995 % the same, largest difference 0.036 |  | pass |
| P4 | MsCPUBusy |  | 99.995 % the same, largest difference 0.032 |  | pass |
| P10 | MsCPUWait |  | 99.990 % the same, largest difference 0.036 |  | pass |
| P10 | MsGPULatency |  | 99.928 % the same, largest difference 0.089 |  | pass |
| P10 | MsGPUTime |  | 99.857 % the same, largest difference 0.089 |  | fail |
| P4 | MsGPUBusy |  | 99.845 % the same, largest difference 0.089 |  | fail |
| P10 | MsGPUWait |  | 99.989 % the same, largest difference 0.083 |  | pass |
| P10 | MsAnimationError |  | 99.838 % the same, largest difference 0.089 |  | fail |
| P10 | MsFlipDelay |  | 100.000 % the same |  | pass |
| P10 | MsAllInputToPhotonLatency |  | 100.000 % the same |  | pass |
| P10 | MsClickToPhotonLatency |  | 100.000 % the same |  | pass |
| P7 | Frames | 132436 | 132436 |  | pass |
| P7 | Seconds | 136.5 | 136.5 |  | pass |
| P7 | AvgFps | 970.2 | 970.2 |  | pass |
| P7 | P1Fps | 333.8 | 333.8 |  | pass |
| P7 | Low1 | 185.5 | 185.5 |  | pass |
| P7 | Low01 | 50.1 | 50.1 |  | pass |
| P7 | MedianMs | 0.89 | 0.89 |  | pass |
| P7 | P99Ms | 2.996 | 2.996 |  | pass |
| P7 | LongestMs | 334.01 | 334.01 |  | pass |
| P7 | Over5ms | 383 | 383 |  | pass |
| P7 | Over8ms | 49 | 49 |  | pass |
| P7 | SlowPercent | 5.16 | 5.16 |  | pass |
| P7 | StdDevMs | 1.585 | 1.585 |  | pass |
| P7 | CpuBusyMs | 0.944 | 0.944 |  | pass |
| P7 | GpuBusyMs | 0.742 | 0.742 |  | pass |
| P7 | GpuBoundPercent | 35 | 34.9 |  | fail |
| P7 | LatencyMs | 2.37 | 2.37 |  | pass |
| P7 | LatencyP99Ms | 14.14 | 14.14 |  | pass |
| P7 | PresentMode | Hardware: Independent Flip | Hardware: Independent Flip |  | pass |
| P7 | ModePercent | 100 | 100 |  | pass |
