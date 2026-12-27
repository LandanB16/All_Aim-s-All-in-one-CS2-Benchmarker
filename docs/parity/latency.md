# LatencyMon and cs2-latency

- 2026-12-27 05:29, 3 runs of 20 s, both at the same time
- Referee for the DPC counts: the counter of Windows itself (SystemInterruptInformation)
- Runs in which Windows dropped events of ours: 0

## Result per line

| # | Item | Allowed | Against the original | Against the referee |
|---|---|---|---|---|
| L1 | Answer to a start, ms | 250 ms | pass (3 of 3) |  |
| L2 | Measured time, s | 1 s | pass (3 of 3) | pass (3 of 3) |
| L3 | Longest DPC, µs | 5 % or 2 µs | **fail** (0 of 3) |  |
| L4 | Driver of the longest DPC | same | **fail** (0 of 3) |  |
| L5 | Time in DPCs, % | 5 % or 0.02 points | pass (3 of 3) |  |
| L6 | Driver with the most DPC time | same | **fail** (1 of 3) |  |
| L7 | Longest ISR, all kinds, µs | 5 % or 2 µs | **fail** (0 of 3) |  |
| L7 | Longest ISR of a line, µs | 5 % or 2 µs | **fail** (2 of 3) |  |
| L8 | CPU 0 DPC time, s | 5 % or 0.005 s | **fail** (0 of 3) |  |
| L13 | CPU 0 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 0 ISR time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L8 | CPU 1 DPC time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L13 | CPU 1 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 1 ISR time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L8 | CPU 2 DPC time, s | 5 % or 0.005 s | **fail** (0 of 3) |  |
| L13 | CPU 2 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 2 ISR time, s | 5 % or 0.005 s | **fail** (0 of 3) |  |
| L8 | CPU 3 DPC time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L13 | CPU 3 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 3 ISR time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L8 | CPU 4 DPC time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L13 | CPU 4 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 4 ISR time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L8 | CPU 5 DPC time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L13 | CPU 5 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 5 ISR time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L8 | CPU 6 DPC time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L13 | CPU 6 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 6 ISR time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L8 | CPU 7 DPC time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L13 | CPU 7 DPC count | 5 % or 10 | **fail** (0 of 3) | pass (3 of 3) |
| L15 | CPU 7 ISR time, s | 5 % or 0.005 s | pass (3 of 3) |  |
| L9 | Hard page faults | 5 % or 5 | pass (3 of 3) |  |
| L10 | Interrupt to process, highest, µs | 50 % or 50 µs | **fail** (2 of 3) |  |
| L16 | Interrupt to DPC, highest, µs | 50 % or 50 µs | pass (3 of 3) |  |

## What the failed lines mean

LatencyMon does not see all events on this PC. In run 1 it counted 4 DPCs of `Wdf01000.sys` and 93 of `nvlddmkm.sys`; ours counted 148 and 1,025 in the same 20 s. Where it misses events it also misses the longest ones, which fails L3, L4, L6, L8 and L13. This is not caused by running both at once: alone it counted 6,319 of 12,686 DPCs (see below). It also leaves out interrupts that are sent as messages, which fails L7 and L15 on CPU 2: the graphics card uses these.

| DPCs in 12 s | Counter of Windows | cs2-latency | LatencyMon |
|---|---|---|---|
| ours alone | 11,466 | 11,561 | |
| LatencyMon alone | 12,686 | | 6,319 |
| both | 11,578 | 11,671 | 3,605 |

Durations against the time that Windows adds up itself for the busiest CPU (20 s, ours alone; Windows counts in steps of 15.6 ms, so the quiet CPUs cannot be judged):

| CPU 2 | Windows | cs2-latency |
|---|---|---|
| time in ISRs | 750.0 ms | 759.1 ms |
| time in DPCs | 62.5 ms | 66.5 ms |

L10 is the longest of many short waits. The two programs wait at different moments, so they meet different worst cases: 1 of 3 runs was outside the allowed difference (32.1 and 97.1 µs).

Hard page faults against the counter of Windows for reads that page faults caused (`PageReadIoCount`), while a mapped file was read whose content was not in memory:

| Test | Windows | cs2-latency |
|---|---|---|
| 1 | 1,249 | 1,249 |
| 2 | 1,288 | 1,288 |

While CS2 runs (110 s of the Dust2 flight, two flights, table at the end) the longest DPC and its driver are the same in both programs: 293.6 and 293.7 µs, then 291.4 and 291.4 µs, `dxgkrnl.sys`. LatencyMon counts 96 % of the DPCs of the busy CPU 2 then, but only 15 to 60 % on the others. It does not show that interrupts of the graphics card kept CPU 2 busy for 13.6 s of 110 s.

Per program (L14) LatencyMon showed 36 and 28 page faults where ours counted 105 and 106. Its own table (67) does not add up to its report (133).

## Run 1

| # | Item | Original | Ours | Referee | Result |
|---|---|---|---|---|---|
| L1 | Answer to a start, ms | click | 0.304 |  | pass |
| L2 | Measured time, s | 19 | 20 | 20 | pass |
| L3 | Longest DPC, µs | 43.343 | 78 |  | fail |
| L4 | Driver of the longest DPC | dxgkrnl.sys | nvlddmkm.sys |  | fail |
| L5 | Time in DPCs, % | 0.005 | 0.024 |  | pass |
| L6 | Driver with the most DPC time | ntoskrnl.exe | ntoskrnl.exe |  | pass |
| L7 | Longest ISR, all kinds, µs | 0.711 | 101.6 |  | fail |
| L7 | Longest ISR of a line, µs | 0.711 | 2.9 |  | fail |
| L8 | CPU 0 DPC time, s | 0.006 | 0.012 |  | fail |
| L13 | CPU 0 DPC count | 7206 | 12894 | 12747 | fail |
| L15 | CPU 0 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 1 DPC time, s | 0 | 0.003 |  | pass |
| L13 | CPU 1 DPC count | 170 | 1228 | 1228 | fail |
| L15 | CPU 1 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 2 DPC time, s | 0.001 | 0.018 |  | fail |
| L13 | CPU 2 DPC count | 153 | 1765 | 1765 | fail |
| L15 | CPU 2 ISR time, s | 0 | 0.02 |  | fail |
| L8 | CPU 3 DPC time, s | 0 | 0.003 |  | pass |
| L13 | CPU 3 DPC count | 21 | 551 | 551 | fail |
| L15 | CPU 3 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 4 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 4 DPC count | 0 | 344 | 344 | fail |
| L15 | CPU 4 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 5 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 5 DPC count | 82 | 280 | 280 | fail |
| L15 | CPU 5 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 6 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 6 DPC count | 26 | 338 | 338 | fail |
| L15 | CPU 6 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 7 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 7 DPC count | 0 | 408 | 408 | fail |
| L15 | CPU 7 ISR time, s | 0 | 0 |  | pass |
| L9 | Hard page faults | 2 | 1 |  | pass |
| L10 | Interrupt to process, highest, µs | 32.1 | 97.1 |  | fail |
| L16 | Interrupt to DPC, highest, µs | 29 | 36.3 |  | pass |

## Run 2

| # | Item | Original | Ours | Referee | Result |
|---|---|---|---|---|---|
| L1 | Answer to a start, ms | click | 0.125 |  | pass |
| L2 | Measured time, s | 19 | 20 | 20 | pass |
| L3 | Longest DPC, µs | 67.058 | 177.9 |  | fail |
| L4 | Driver of the longest DPC | dxgkrnl.sys | nvlddmkm.sys |  | fail |
| L5 | Time in DPCs, % | 0.005 | 0.024 |  | pass |
| L6 | Driver with the most DPC time | ntoskrnl.exe | nvlddmkm.sys |  | fail |
| L7 | Longest ISR, all kinds, µs | 0.271 | 91.9 |  | fail |
| L7 | Longest ISR of a line, µs | 0.271 | 1.2 |  | pass |
| L8 | CPU 0 DPC time, s | 0.004 | 0.011 |  | fail |
| L13 | CPU 0 DPC count | 4686 | 13249 | 13124 | fail |
| L15 | CPU 0 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 1 DPC time, s | 0 | 0.003 |  | pass |
| L13 | CPU 1 DPC count | 146 | 1282 | 1282 | fail |
| L15 | CPU 1 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 2 DPC time, s | 0.003 | 0.018 |  | fail |
| L13 | CPU 2 DPC count | 243 | 1632 | 1632 | fail |
| L15 | CPU 2 ISR time, s | 0 | 0.02 |  | fail |
| L8 | CPU 3 DPC time, s | 0 | 0.002 |  | pass |
| L13 | CPU 3 DPC count | 13 | 477 | 477 | fail |
| L15 | CPU 3 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 4 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 4 DPC count | 0 | 421 | 421 | fail |
| L15 | CPU 4 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 5 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 5 DPC count | 117 | 265 | 265 | fail |
| L15 | CPU 5 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 6 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 6 DPC count | 3 | 411 | 411 | fail |
| L15 | CPU 6 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 7 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 7 DPC count | 0 | 263 | 263 | fail |
| L15 | CPU 7 ISR time, s | 0 | 0 |  | pass |
| L9 | Hard page faults | 2 | 1 |  | pass |
| L10 | Interrupt to process, highest, µs | 57.3 | 36.4 |  | pass |
| L16 | Interrupt to DPC, highest, µs | 54.4 | 32.6 |  | pass |

## Run 3

| # | Item | Original | Ours | Referee | Result |
|---|---|---|---|---|---|
| L1 | Answer to a start, ms | click | 0.127 |  | pass |
| L2 | Measured time, s | 19 | 20 | 20 | pass |
| L3 | Longest DPC, µs | 46.87 | 50.4 |  | fail |
| L4 | Driver of the longest DPC | nvlddmkm.sys | dxgkrnl.sys |  | fail |
| L5 | Time in DPCs, % | 0.004 | 0.023 |  | pass |
| L6 | Driver with the most DPC time | ntoskrnl.exe | nvlddmkm.sys |  | fail |
| L7 | Longest ISR, all kinds, µs | 0.481 | 72.6 |  | fail |
| L7 | Longest ISR of a line, µs | 0.481 | 1.3 |  | pass |
| L8 | CPU 0 DPC time, s | 0.005 | 0.011 |  | fail |
| L13 | CPU 0 DPC count | 6089 | 13346 | 13212 | fail |
| L15 | CPU 0 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 1 DPC time, s | 0 | 0.003 |  | pass |
| L13 | CPU 1 DPC count | 166 | 1181 | 1181 | fail |
| L15 | CPU 1 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 2 DPC time, s | 0.001 | 0.017 |  | fail |
| L13 | CPU 2 DPC count | 124 | 1619 | 1619 | fail |
| L15 | CPU 2 ISR time, s | 0 | 0.021 |  | fail |
| L8 | CPU 3 DPC time, s | 0 | 0.002 |  | pass |
| L13 | CPU 3 DPC count | 3 | 403 | 403 | fail |
| L15 | CPU 3 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 4 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 4 DPC count | 0 | 262 | 262 | fail |
| L15 | CPU 4 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 5 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 5 DPC count | 125 | 335 | 335 | fail |
| L15 | CPU 5 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 6 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 6 DPC count | 0 | 425 | 425 | fail |
| L15 | CPU 6 ISR time, s | 0 | 0 |  | pass |
| L8 | CPU 7 DPC time, s | 0 | 0.001 |  | pass |
| L13 | CPU 7 DPC count | 14 | 274 | 274 | fail |
| L15 | CPU 7 ISR time, s | 0 | 0 |  | pass |
| L9 | Hard page faults | 0 | 0 |  | pass |
| L10 | Interrupt to process, highest, µs | 34 | 44.2 |  | pass |
| L16 | Interrupt to DPC, highest, µs | 29.6 | 41.7 |  | pass |

## While CS2 runs

| # | Item | Original | Ours | Referee | Result |
|---|---|---|---|---|---|
| L2 | Measured time, s | 109 | 110 | 110.125 | pass |
| L3 | Longest DPC, µs | 291.368 | 291.4 |  | pass |
| L4 | Driver of the longest DPC | dxgkrnl.sys | dxgkrnl.sys |  | pass |
| L5 | Time in DPCs, % | 1.097 | 1.174 |  | fail |
| L6 | Driver with the most DPC time | dxgkrnl.sys | dxgkrnl.sys |  | pass |
| L7 | Longest ISR, all kinds, µs | 29.567 | 195.6 |  | fail |
| L7 | Longest ISR of a line, µs | 29.567 | 30 |  | pass |
| L8 | CPU 0 DPC time, s | 0.105 | 0.185 |  | fail |
| L13 | CPU 0 DPC count | 48991 | 83087 |  | fail |
| L15 | CPU 0 ISR time, s | 0.035 | 0.062 |  | fail |
| L8 | CPU 1 DPC time, s | 0.013 | 0.045 |  | fail |
| L13 | CPU 1 DPC count | 2872 | 10939 |  | fail |
| L15 | CPU 1 ISR time, s | 0 | 0.001 |  | pass |
| L8 | CPU 2 DPC time, s | 9.44 | 9.876 |  | pass |
| L13 | CPU 2 DPC count | 1176865 | 1220259 |  | pass |
| L15 | CPU 2 ISR time, s | 0 | 13.636 |  | fail |
| L8 | CPU 3 DPC time, s | 0.009 | 0.043 |  | fail |
| L13 | CPU 3 DPC count | 1798 | 8544 |  | fail |
| L15 | CPU 3 ISR time, s | 0 | 0.002 |  | pass |
| L8 | CPU 4 DPC time, s | 0.015 | 0.053 |  | fail |
| L13 | CPU 4 DPC count | 3008 | 11143 |  | fail |
| L15 | CPU 4 ISR time, s | 0 | 0.002 |  | pass |
| L8 | CPU 5 DPC time, s | 0.013 | 0.038 |  | fail |
| L13 | CPU 5 DPC count | 3231 | 9332 |  | fail |
| L15 | CPU 5 ISR time, s | 0 | 0.001 |  | pass |
| L8 | CPU 6 DPC time, s | 0.006 | 0.037 |  | fail |
| L13 | CPU 6 DPC count | 1616 | 9449 |  | fail |
| L15 | CPU 6 ISR time, s | 0 | 0.001 |  | pass |
| L8 | CPU 7 DPC time, s | 0.009 | 0.064 |  | fail |
| L13 | CPU 7 DPC count | 1968 | 13056 |  | fail |
| L15 | CPU 7 ISR time, s | 0 | 0.001 |  | pass |
| L9 | Hard page faults | 133 | 220 |  | fail |
| L10 | Interrupt to process, highest, µs | 183.6 | 387 |  | fail |
| L16 | Interrupt to DPC, highest, µs | 124.8 | 105.7 |  | pass |
