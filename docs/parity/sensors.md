# HWiNFO64 and cs2-sensors while CS2 runs

- 2026-12-27 07:32, 110 s of the flight over Dust2, both at the same time

## What the lines mean

- 170 of the 307 values of HWiNFO64 have the same name in ours. 144 of them are within 2 %, 161 within 5 %. The rest are usages.
- **Usage (H4, H11).** Ours is the time in which Windows did not run its idle loop. While CS2 runs, that is 3 to 5 points more than HWiNFO64 shows; without CS2 both agree. The cause is not known. Both name the same core as the least busy one, which is what the app uses it for.
- **Effective clock and time awake (H13, H14).** HWiNFO64 takes them from the power controller, which only knows the last moment. Ours are counted by the CPU over the whole time. With a load that changes every 200 ms and the usage of Windows as the referee:

| Core | Usage, Windows | Awake, HWiNFO64 | Awake, ours |
|---|---|---|---|
| 0 | 19.4 % | 26.2 % | 19.7 % |
| 5 | 29.8 % | 25.9 % | 30.7 % |
| 7 | 41.4 % | 36.1 % | 41.7 % |

- **Core stretching (H15).** HWiNFO64's values give 100.6 to 101.3 %, which is more than is possible, ours 99.6 to 99.7 %. The verdict is the same: no stretching.
- CPU time while logging, without CS2: HWiNFO64 18.5 % of one core, ours 5.1 %.

## What cannot be delivered

LibreHardwareMonitor 0.9.6 does not read these on the reference PC, and nothing is shown in their place: hot spot and single memory chips of the graphics card, its rails and PCIe error counters (68 values), voltages of the memory modules (20), memory timings (9), the chipset temperature, some inputs of the board, the thermal limits of the CPU. A driver of our own would not help with the graphics card: its driver only gives them through an interface that is not documented.

Places in the table of the power controller were found by comparing values, for table version 0x620105 only. Another CPU gets the values that LibreHardwareMonitor and the counters of the CPU give.

## Result per line

| # | Item | Allowed | Against the original | Against the referee |
|---|---|---|---|---|
| H1 | Time between two lines, ms | 15 ms | pass (1 of 1) | pass (1 of 1) |
| H1 | Part of the time that is covered, % | 95 % | pass (1 of 1) |  |
| H3 | Core Clocks (avg) | 1 % | pass (1 of 1) |  |
| H4 | Total CPU Usage | 3 units | **fail** (0 of 1) |  |
| H5 | CPU (Tctl/Tdie) | 1.5 units | pass (1 of 1) |  |
| H6 | CPU Package Power | 3 % | pass (1 of 1) |  |
| H7 | GPU Clock | 1 % | pass (1 of 1) |  |
| H8 | GPU Core Load | 3 units | pass (1 of 1) |  |
| H9 | GPU Temperature | 1 units | pass (1 of 1) |  |
| H10 | GPU Power | 3 % | pass (1 of 1) |  |
| H11 | Core 0 Usage | 3 points | pass (1 of 1) |  |
| H12 | Core 0 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 0 Effective Clock | 2 % | **fail** (0 of 1) |  |
| H14 | Core 0 C0 Residency | 3 points | pass (1 of 1) |  |
| H11 | Core 1 Usage | 3 points | pass (1 of 1) |  |
| H12 | Core 1 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 1 Effective Clock | 2 % | **fail** (0 of 1) |  |
| H14 | Core 1 C0 Residency | 3 points | pass (1 of 1) |  |
| H11 | Core 2 Usage | 3 points | **fail** (0 of 1) |  |
| H12 | Core 2 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 2 Effective Clock | 2 % | pass (1 of 1) |  |
| H14 | Core 2 C0 Residency | 3 points | pass (1 of 1) |  |
| H11 | Core 3 Usage | 3 points | **fail** (0 of 1) |  |
| H12 | Core 3 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 3 Effective Clock | 2 % | **fail** (0 of 1) |  |
| H14 | Core 3 C0 Residency | 3 points | pass (1 of 1) |  |
| H11 | Core 4 Usage | 3 points | **fail** (0 of 1) |  |
| H12 | Core 4 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 4 Effective Clock | 2 % | **fail** (0 of 1) |  |
| H14 | Core 4 C0 Residency | 3 points | pass (1 of 1) |  |
| H11 | Core 5 Usage | 3 points | pass (1 of 1) |  |
| H12 | Core 5 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 5 Effective Clock | 2 % | pass (1 of 1) |  |
| H14 | Core 5 C0 Residency | 3 points | pass (1 of 1) |  |
| H11 | Core 6 Usage | 3 points | **fail** (0 of 1) |  |
| H12 | Core 6 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 6 Effective Clock | 2 % | pass (1 of 1) |  |
| H14 | Core 6 C0 Residency | 3 points | pass (1 of 1) |  |
| H11 | Core 7 Usage | 3 points | **fail** (0 of 1) |  |
| H12 | Core 7 Clock | 1 % | pass (1 of 1) |  |
| H13 | Core 7 Effective Clock | 2 % | pass (1 of 1) |  |
| H14 | Core 7 C0 Residency | 3 points | pass (1 of 1) |  |
| H15 | Core 0, clock really reached, % | 1 points | **fail** (0 of 1) |  |
| H15 | Core 1, clock really reached, % | 1 points | **fail** (0 of 1) |  |
| H15 | Core 2, clock really reached, % | 1 points | **fail** (0 of 1) |  |
| H15 | Core 3, clock really reached, % | 1 points | **fail** (0 of 1) |  |
| H15 | Core 4, clock really reached, % | 1 points | **fail** (0 of 1) |  |
| H15 | Core 5, clock really reached, % | 1 points | **fail** (0 of 1) |  |
| H15 | Core 6, clock really reached, % | 1 points | **fail** (0 of 1) |  |
| H15 | Core 7, clock really reached, % | 1 points | pass (1 of 1) |  |

## Run 1

| # | Item | Original | Ours | Referee | Result |
|---|---|---|---|---|---|
| H1 | Time between two lines, ms | 253 | 250 | 250 | pass |
| H1 | Part of the time that is covered, % | 99.811 | 99.887 |  | pass |
| H3 | Core Clocks (avg) | 5215.597 | 5224.851 |  | pass |
| H4 | Total CPU Usage | 63.766 | 66.83 |  | fail |
| H5 | CPU (Tctl/Tdie) | 59.016 | 59.049 |  | pass |
| H6 | CPU Package Power | 73.155 | 73.149 |  | pass |
| H7 | GPU Clock | 3150.221 | 3150.145 |  | pass |
| H8 | GPU Core Load | 71.364 | 71.336 |  | pass |
| H9 | GPU Temperature | 53.646 | 53.638 |  | pass |
| H10 | GPU Power | 144.826 | 145.075 |  | pass |
| H11 | Core 0 Usage | 77.247 | 76.678 |  | pass |
| H12 | Core 0 Clock | 5215.6 | 5225 |  | pass |
| H13 | Core 0 Effective Clock | 4213.85 | 4074.464 |  | fail |
| H14 | Core 0 C0 Residency | 80.118 | 78.215 |  | pass |
| H11 | Core 1 Usage | 60.546 | 63.17 |  | pass |
| H12 | Core 1 Clock | 5215.6 | 5224.771 |  | pass |
| H13 | Core 1 Effective Clock | 3280.4 | 3196.125 |  | fail |
| H14 | Core 1 C0 Residency | 62.245 | 61.381 |  | pass |
| H11 | Core 2 Usage | 66.47 | 70.495 |  | fail |
| H12 | Core 2 Clock | 5215.6 | 5224.86 |  | pass |
| H13 | Core 2 Effective Clock | 3572.047 | 3509.167 |  | pass |
| H14 | Core 2 C0 Residency | 67.885 | 67.375 |  | pass |
| H11 | Core 3 Usage | 53.624 | 56.739 |  | fail |
| H12 | Core 3 Clock | 5215.6 | 5224.911 |  | pass |
| H13 | Core 3 Effective Clock | 2895.912 | 2822.73 |  | fail |
| H14 | Core 3 C0 Residency | 54.843 | 54.217 |  | pass |
| H11 | Core 4 Usage | 52.131 | 55.806 |  | fail |
| H12 | Core 4 Clock | 5215.576 | 5224.724 |  | pass |
| H13 | Core 4 Effective Clock | 2828.839 | 2759.431 |  | fail |
| H14 | Core 4 C0 Residency | 53.703 | 52.998 |  | pass |
| H11 | Core 5 Usage | 57.245 | 60.161 |  | pass |
| H12 | Core 5 Clock | 5215.6 | 5224.944 |  | pass |
| H13 | Core 5 Effective Clock | 3086.886 | 3034.687 |  | pass |
| H14 | Core 5 C0 Residency | 58.586 | 58.279 |  | pass |
| H11 | Core 6 Usage | 67.274 | 71.807 |  | fail |
| H12 | Core 6 Clock | 5215.6 | 5224.832 |  | pass |
| H13 | Core 6 Effective Clock | 3603.782 | 3557.12 |  | pass |
| H14 | Core 6 C0 Residency | 68.493 | 68.3 |  | pass |
| H11 | Core 7 Usage | 75.591 | 79.753 |  | fail |
| H12 | Core 7 Clock | 5215.6 | 5224.771 |  | pass |
| H13 | Core 7 Effective Clock | 4002.205 | 3981.521 |  | pass |
| H14 | Core 7 C0 Residency | 76.283 | 76.443 |  | pass |
| H15 | Core 0, clock really reached, % | 100.852 | 99.703 |  | fail |
| H15 | Core 1, clock really reached, % | 101.088 | 99.658 |  | fail |
| H15 | Core 2, clock really reached, % | 100.883 | 99.683 |  | fail |
| H15 | Core 3, clock really reached, % | 101.287 | 99.639 |  | fail |
| H15 | Core 4, clock really reached, % | 101.052 | 99.647 |  | fail |
| H15 | Core 5, clock really reached, % | 101.066 | 99.662 |  | fail |
| H15 | Core 6, clock really reached, % | 100.887 | 99.674 |  | fail |
| H15 | Core 7, clock really reached, % | 100.588 | 99.683 |  | pass |

## Every value of HWiNFO64 (307) and ours (240)

| Device | HWiNFO64 | Average | Ours, same name | Average |
|---|---|---|---|---|
| System: ASUS  | Virtual Memory Committed [MB] | 13940.694 | yes | 13941.027 |
| System: ASUS  | Virtual Memory Available [MB] | 34893.744 | yes | 34894.419 |
| System: ASUS  | Virtual Memory Load [%] | 28.499 | yes | 28.548 |
| System: ASUS  | Physical Memory Used [MB] | 11043.774 | yes | 11040.359 |
| System: ASUS  | Physical Memory Available [MB] | 21406.687 | yes | 21411.088 |
| System: ASUS  | Physical Memory Load [%] | 33.981 | yes | 34.017 |
| System: ASUS  | Page File Usage [%] | 6.9 |  |  |
| System: ASUS  | Page File Total [MB] | 16384 |  |  |
| System: ASUS  | Page File Used [MB] | 1130 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core VIDs (avg) [V] | 1.177 | yes | 1.177 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 0 VID [V] | 1.151 | yes | 1.151 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 1 VID [V] | 1.176 | yes | 1.177 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 2 VID [V] | 1.18 | yes | 1.18 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 3 VID [V] | 1.179 | yes | 1.179 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 4 VID [V] | 1.177 | yes | 1.178 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 5 VID [V] | 1.154 | yes | 1.154 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 6 VID [V] | 1.198 | yes | 1.198 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 7 VID [V] | 1.2 | yes | 1.2 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core Clocks (avg) [MHz] | 5215.597 | yes | 5224.851 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 0 Clock [MHz] | 5215.6 | yes | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 1 Clock [MHz] | 5215.6 | yes | 5224.771 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 2 Clock [MHz] | 5215.6 | yes | 5224.86 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 3 Clock [MHz] | 5215.6 | yes | 5224.911 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 4 Clock [MHz] | 5215.576 | yes | 5224.724 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 5 Clock [MHz] | 5215.6 | yes | 5224.944 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 6 Clock [MHz] | 5215.6 | yes | 5224.832 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 7 Clock [MHz] | 5215.6 | yes | 5224.771 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Bus Clock [MHz] | 99.8 | yes | 99.8 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core Effective Clocks (avg) [MHz] | 3435.433 | yes | 3366.902 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 0 Effective Clock [MHz] | 4213.85 | yes | 4074.464 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 1 Effective Clock [MHz] | 3280.4 | yes | 3196.125 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 2 Effective Clock [MHz] | 3572.047 | yes | 3509.167 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 3 Effective Clock [MHz] | 2895.912 | yes | 2822.73 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 4 Effective Clock [MHz] | 2828.839 | yes | 2759.431 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 5 Effective Clock [MHz] | 3086.886 | yes | 3034.687 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 6 Effective Clock [MHz] | 3603.782 | yes | 3557.12 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 7 Effective Clock [MHz] | 4002.205 | yes | 3981.521 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Average Effective Clock [MHz] | 3435.492 | yes | 3366.383 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core Usage (avg) [%] | 63.767 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 0 Usage [%] | 77.247 | yes | 76.678 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 1 Usage [%] | 60.546 | yes | 63.17 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 2 Usage [%] | 66.47 | yes | 70.495 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 3 Usage [%] | 53.624 | yes | 56.739 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 4 Usage [%] | 52.131 | yes | 55.806 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 5 Usage [%] | 57.245 | yes | 60.161 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 6 Usage [%] | 67.274 | yes | 71.807 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 7 Usage [%] | 75.591 | yes | 79.753 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Max CPU/Thread Usage [%] | 77.666 | yes | 86.113 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Total CPU Usage [%] | 63.766 | yes | 66.83 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core Ratios (avg) [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 0 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 1 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 2 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 3 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 4 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 5 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 6 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D | Core 7 Ratio [x] | 52.3 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Package C6 Residency [%] | 0 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core C0 Residency (avg) [%] | 65.271 | yes | 64.651 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 0 C0 Residency [%] | 80.118 | yes | 78.215 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 1 C0 Residency [%] | 62.245 | yes | 61.381 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 2 C0 Residency [%] | 67.885 | yes | 67.375 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 3 C0 Residency [%] | 54.843 | yes | 54.217 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 4 C0 Residency [%] | 53.703 | yes | 52.998 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 5 C0 Residency [%] | 58.586 | yes | 58.279 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 6 C0 Residency [%] | 68.493 | yes | 68.3 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 7 C0 Residency [%] | 76.283 | yes | 76.443 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core C1 Residency (avg) [%] | 34.729 | yes | 34.046 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 0 C1 Residency [%] | 19.882 | yes | 21.48 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 1 C1 Residency [%] | 37.755 | yes | 37.26 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 2 C1 Residency [%] | 32.115 | yes | 31.589 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 3 C1 Residency [%] | 45.157 | yes | 44.212 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 4 C1 Residency [%] | 46.297 | yes | 44.862 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 5 C1 Residency [%] | 41.414 | yes | 39.747 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 6 C1 Residency [%] | 31.507 | yes | 30.634 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 7 C1 Residency [%] | 23.717 | yes | 22.598 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core C6 Residency (avg) [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 0 C6 Residency [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 1 C6 Residency [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 2 C6 Residency [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 3 C6 Residency [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 4 C6 Residency [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 5 C6 Residency [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 6 C6 Residency [%] | 0 | yes | 0 |
| CPU [#0]: AMD Ryzen 7 9800X3D: C-State Residency | Core 7 C6 Residency [%] | 0 | yes | 0 |
| Memory Timings | Memory Clock [MHz] | 2994.628 |  |  |
| Memory Timings | Memory Clock Ratio [x] | 30 |  |  |
| Memory Timings | Tcas [T] | 36 |  |  |
| Memory Timings | Trcd [T] | 38 |  |  |
| Memory Timings | Trp [T] | 38 |  |  |
| Memory Timings | Tras [T] | 76 |  |  |
| Memory Timings | Trc [T] | 118 |  |  |
| Memory Timings | Trfc [T] | 884 |  |  |
| Memory Timings | Command Rate [T] | 1 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU (Tctl/Tdie) [°C] | 59.016 | yes | 59.049 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU Die (average) [°C] | 54.404 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU CCD1 (Tdie) [°C] | 54.512 | yes | 53.417 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core Temperatures (avg) [°C] | 50.779 | yes | 50.916 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core0 (CCD1) [°C] | 51.733 | yes | 52.19 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core1 (CCD1) [°C] | 48.912 | yes | 49.024 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core2 (CCD1) [°C] | 51.553 | yes | 51.688 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core3 (CCD1) [°C] | 49.491 | yes | 49.588 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core4 (CCD1) [°C] | 51.319 | yes | 51.452 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core5 (CCD1) [°C] | 50.124 | yes | 50.262 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core6 (CCD1) [°C] | 51.958 | yes | 52.007 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core7 (CCD1) [°C] | 51.132 | yes | 51.131 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | L3 Temperatures (avg) [°C] | 44.705 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | L3 Cache (CCD1) [°C] | 44.705 | yes | 44.702 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU IOD Hotspot [°C] | 50.129 | yes | 50.123 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU VDDCR_VDD VRM (SVI3 TFN) [°C] | 36.97 | yes | 36.97 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU VDDCR_SOC VRM (SVI3 TFN) [°C] | 37.391 | yes | 37.392 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU VDD_MISC VRM (SVI3 TFN) [°C] | 40.224 | yes | 40.223 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU VDDCR_VDD Voltage (SVI3 TFN) [V] | 1.205 | yes | 1.204 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU VDDCR_SOC Voltage (SVI3 TFN) [V] | 1.239 | yes | 1.239 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU VDD_MISC Voltage (SVI3 TFN) [V] | 1.1 | yes | 1.1 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU Core Current (SVI3 TFN) [A] | 39.065 | yes | 39.347 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | SoC Current (SVI3 TFN) [A] | 11.795 | yes | 11.787 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU TDC [A] | 39.036 | yes | 39.4 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU EDC [A] | 67.188 | yes | 65.094 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | MISC Current (SVI3 TFN) [A] | 4.848 | yes | 4.85 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU Package Power [W] | 73.155 | yes | 73.149 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core Powers (avg) [W] | 5.137 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 0 Power [W] | 5.491 | yes | 5.589 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 1 Power [W] | 5.013 | yes | 4.993 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 2 Power [W] | 4.805 | yes | 4.785 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 3 Power [W] | 4.719 | yes | 4.692 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 4 Power [W] | 4.654 | yes | 4.598 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 5 Power [W] | 4.953 | yes | 4.935 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 6 Power [W] | 5.421 | yes | 5.402 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core 7 Power [W] | 6.04 | yes | 6.036 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU Core Power (SVI3 TFN) [W] | 47.025 | yes | 47.348 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU SoC Power (SVI3 TFN) [W] | 14.613 | yes | 14.604 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Core+SoC+MISC Power (SVI3 TFN) [W] | 66.971 | yes | 67.287 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU PPT [W] | 73.273 | yes | 73.679 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Infinity Fabric Clock (FCLK) [MHz] | 2096.219 | yes | 2100 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Memory Controller Clock (UCLK) [MHz] | 2994.628 | yes | 3000 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | L3 Clocks (avg) [MHz] | 5228.255 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | L3 Cache (CCD1) [MHz] | 5228.255 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Frequency Limit - Global [MHz] | 5250 | yes | 5250 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU PPT Limit [%] | 45.23 | yes | 45.482 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU TDC Limit [%] | 32.531 | yes | 32.834 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU EDC Limit [%] | 37.33 | yes | 36.169 |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | CPU PPT FAST Limit [%] | 45.23 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Thermal Limit [%] | 57.268 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Thermal Throttling (HTC) [Yes/No] | 0 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Thermal Throttling (PROCHOT CPU) [Yes/No] | 0 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Thermal Throttling (PROCHOT EXT) [Yes/No] | 0 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | DRAM Read Bandwidth [GB/s] | 2.889 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | DRAM Write Bandwidth [GB/s] | 1.342 |  |  |
| CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced | Average Active Core Count [] | 5.221 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Motherboard [°C] | 35.081 | yes | 35.079 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | CPU Package [°C] | 58.565 | yes | 58.827 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | CPU [°C] | 47.514 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Temp9 [°C] | 24 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Vcore [V] | 1.236 | yes | 1.236 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | +5V [V] | 5.02 | yes | 4.962 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | AVSB [V] | 3.424 | yes | 3.424 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | 3VCC [V] | 3.312 | yes | 3.312 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | +12V [V] | 11.888 | yes | 12 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN8 [V] | 1.04 | yes | 1.04 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN4 [V] | 1.003 | yes | 1.003 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | 3VSB [V] | 3.424 | yes | 3.424 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VBAT [V] | 3.296 | yes | 3.296 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VTT [V] | 3.312 | yes | 3.312 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | CPU VDDIO / MC [V] | 1.376 | yes | 1.376 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VMISC [V] | 1.13 | yes | 1.129 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | 1.8V Standby [V] | 1.837 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN3 [V] | 1 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN7 [V] | 1.01 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN9 [V] | 0.832 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VHIF [V] | 1.84 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | CPU SOC [V] | 1.288 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN11 [V] | 0.056 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN12 [V] | 0.048 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN13 [V] | 0.048 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | VIN14 [V] | 0.048 |  |  |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Chassis1 [RPM] | 1774.866 | yes | 1775.524 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | CPU [RPM] | 960.12 | yes | 960.969 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Chassis2 [RPM] | 0 | yes | 0 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Chassis3 [RPM] | 1752.724 | yes | 1753.578 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | CPU_OPT [RPM] | 958.53 | yes | 959.294 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Chassis4 [RPM] | 0 | yes | 0 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | AIO Pump [RPM] | 2286.295 | yes | 2287.743 |
| ASUS TUF GAMING B850M-PLUS WIFI (AMD Chipset) | Chipset 1 (xHCI) [°C] | 57.823 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | SPD Hub Temperature [°C] | 34.048 | yes | 34.076 |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | VDD (SWA) Voltage [V] | 1.365 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | VDDQ (SWB) Voltage [V] | 1.37 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | VPP (SWC) Voltage [V] | 1.816 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | 1.8V VOUT Voltage [V] | 1.8 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | 1.0V VOUT Voltage [V] | 1.005 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | VIN Voltage [V] | 4.982 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | Total Power [W] | 0.838 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | PMIC High Temperature [Yes/No] | 0 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | PMIC Over Voltage [Yes/No] | 0 |  |  |
| DDR5 DIMM [#1]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL A/DIMM 1) | PMIC Under Voltage [Yes/No] | 0 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | SPD Hub Temperature [°C] | 34.102 | yes | 34.076 |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | VDD (SWA) Voltage [V] | 1.365 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | VDDQ (SWB) Voltage [V] | 1.369 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | VPP (SWC) Voltage [V] | 1.816 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | 1.8V VOUT Voltage [V] | 1.8 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | 1.0V VOUT Voltage [V] | 1.005 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | VIN Voltage [V] | 4.993 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | Total Power [W] | 0.154 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | PMIC High Temperature [Yes/No] | 0 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | PMIC Over Voltage [Yes/No] | 0 |  |  |
| DDR5 DIMM [#3]: Micron CP16G60C36U5B.M8D3 (P0 CHANNEL B/DIMM 1) | PMIC Under Voltage [Yes/No] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Temperature [°C] | 53.646 | yes | 53.638 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Junction Temperature [°C] | 55.774 | yes | 55.778 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Hot Spot Temperature [°C] | 60.443 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Chip Temperatures (avg) [°C] | 54.984 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory A0 Temperature [°C] | 55.59 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory A1 Temperature [°C] | 54.558 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory B0 Temperature [°C] | 55.654 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory B1 Temperature [°C] | 55.751 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory C0 Temperature [°C] | 53.558 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory C1 Temperature [°C] | 54.433 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory D0 Temperature [°C] | 54.512 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory D1 Temperature [°C] | 54.724 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Core Voltage [V] | 1.075 | yes | 1.075 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Rail Voltages (avg) [V] | 8.314 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU PCIe +12V Input Voltage [V] | 11.986 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU 12VHPWR Voltage [V] | 11.922 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU MSVDD Output Voltage [V] | 1.035 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Fan1 [RPM] | 899.887 | yes | 901.771 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Fan2 [RPM] | 898.707 | yes | 900.635 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Power [W] | 144.826 | yes | 145.075 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Rail Powers (avg) [W] | 59.846 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU PCIe +12V Input Power [W] | 2.568 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU 12VHPWR Power [W] | 143.257 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Total Core Input Power (sum) [W] | 90.264 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Core (NVVDD) Input Power (sum) [W] | 55.971 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU MSVDD Input Power (sum) [W] | 34.293 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Misc0 Input Power (sum) [W] | 55.296 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Total Core Output Power (sum) [W] | 76.344 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU MSVDD Output Power [W] | 17.317 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Core (NVVDD) Output Power [W] | 59.027 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Core (NVVDD) Output Power [W] | 64.118 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Power Limit (rated) [W] | 360 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Power Limit (max) [W] | 396 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Clock [MHz] | 3150.221 | yes | 3150.145 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Clock [MHz] | 2062.6 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Video Clock [MHz] | 2345.666 | yes | 2345.571 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Effective Clock [MHz] | 3150.956 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Crossbar Clock [MHz] | 2472.631 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU System Domain Clock [MHz] | 2458.207 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Clock (measured) [MHz] | 3154.271 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Clock (measured) [MHz] | 2060.724 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Crossbar Clock (measured) [MHz] | 2478.023 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Core Load [%] | 71.364 | yes | 71.336 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Controller Load [%] | 6.539 | yes | 6.522 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Video Engine Load [%] | 0 | yes | 0 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Bus Load [%] | 93.217 | yes | 92.17 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Usage [%] | 17.908 | yes | 17.91 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU D3D Usages (avg) [%] | 72.782 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU D3D Usage [%] | 72.758 | yes | 75.5 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Fan1 [%] | 25.922 | yes | 25.85 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Fan2 [%] | 25.922 | yes | 25.85 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Performance Limiters (avg) [Yes/No] | 100 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Performance Limit - Power [Yes/No] | 0 | yes | 0 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Performance Limit - Thermal [Yes/No] | 0 | yes | 0 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Performance Limit - Reliability Voltage [Yes/No] | 100 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Performance Limit - Max Operating Voltage [Yes/No] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Performance Limit - Utilization [Yes/No] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Performance Limit - SLI GPUBoost Sync [Yes/No] | 0 | yes | 0 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Total GPU Power [% of TDP] [%] | 40.421 | yes | 40.332 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Total GPU Power (normalized) [% of TDP] [%] | 40.201 | yes | 40.513 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCI Express Error Counters (avg) [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Receiver Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Replay Count [] | 0 | yes | 0 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Replay Rollover Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Bad DLLP Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Bad TLP Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | LCRC Error Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | NAKs Sent Count [] | 1 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | NAKs Received Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Recovery Count [] | 5 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Correctable Error Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Non-Fatal Error Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Fatal Error Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | Unsupported Request Count [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 0 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 1 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 2 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 3 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 4 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 5 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 6 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 7 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 8 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 9 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 10 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 11 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 12 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 13 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 14 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Lane 15 Errors [] | 0 |  |  |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Available [MB] | 13382.694 | yes | 13381.739 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU Memory Allocated [MB] | 2920.306 | yes | 2920.261 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU D3D Memory Dedicated [MB] | 2605.691 | yes | 2606.116 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | GPU D3D Memory Dynamic [MB] | 61.756 | yes | 61.786 |
| dGPU [#0]: NVIDIA GeForce RTX 5080: PNY GeForce RTX 5080 Triple Fan OC | PCIe Link Speed [GT/s] | 8 | yes | 8 |
| Network: Realtek USB GbE Family Controller - Ethernet | Total DL [MB] | 11473 | yes | 11473.013 |
| Network: Realtek USB GbE Family Controller - Ethernet | Total UP [MB] | 307 | yes | 307.13 |
| Network: Realtek USB GbE Family Controller - Ethernet | Current DL rate [KB/s] | 1.461 | yes | 1.442 |
| Network: Realtek USB GbE Family Controller - Ethernet | Current UP rate [KB/s] | 0.234 | yes | 0.22 |
| Windows Hardware Errors (WHEA) | Total Errors [] | 0 | yes | 0 |

Only in ours:

| Device | Name | Average |
|---|---|---|
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core Clocks (avg) [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 0 Clock [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 1 Clock [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 2 Clock [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 3 Clock [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 4 Clock [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 5 Clock [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 6 Clock [MHz] | 5225 |
| CPU [#0]: AMD Ryzen 7 9800X3D | Momentary Core 7 Clock [MHz] | 5225 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Voltage #13 [V] | 1.04 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Voltage #14 [V] | 1 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Voltage #15 [V] | 1.01 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Temperature #1 [°C] | 37.873 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Temperature #3 [°C] | 3 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Temperature #4 [°C] | 6 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Temperature #5 [°C] | 19 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Temperature #6 [°C] | 25 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Fan #1 Control [%] | 69.509 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Fan #2 Control [%] | 32.119 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Fan #3 Control [%] | 71.233 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Fan #4 Control [%] | 69.526 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Fan #5 Control [%] | 60 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Fan #6 Control [%] | 100 |
| ASUS TUF GAMING B850M-PLUS WIFI (Nuvoton NCT6701D) | Fan #7 Control [%] | 72.357 |
| GPU: NVIDIA GeForce RTX 5080 | GPU Memory Clock (effective) [MHz] | 16501 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Copy [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Copy [%] | 0.239 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Copy [%] | 0.411 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Copy [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Copy [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Copy [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D JPEG Decode 1 [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Optical Flow Accelerator 0 [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Security [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Security_1 [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Video Decode [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Video Decode [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Video Encode [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D Video Encode [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | D3D VR [%] | 0 |
| GPU: NVIDIA GeForce RTX 5080 | GPU Memory Total [MB] | 16303 |
| GPU: NVIDIA GeForce RTX 5080 | GPU PCIe Rx [MB/s] | 893.757 |
| GPU: NVIDIA GeForce RTX 5080 | GPU PCIe Tx [MB/s] | 173.348 |
| GPU: NVIDIA GeForce RTX 5080 | GPU Shader Clock [MHz] | 3150.161 |
| GPU: NVIDIA GeForce RTX 5080 | GPU Power Limit [W] | 396 |
| System: Micron Technology - CP16G60C36U5B.M8D3 (#3) | SPD Hub Temperature [°C] | 34.135 |
| Sabrent SB-ROCKET-NVMe4-1TB | Composite Temperature [°C] | 36.853 |
| Sabrent SB-ROCKET-NVMe4-1TB | Warning Temperature [°C] | 89 |
| Sabrent SB-ROCKET-NVMe4-1TB | Critical Temperature [°C] | 94 |
| Sabrent SB-ROCKET-NVMe4-1TB | Used Space [%] | 24.8 |
| Sabrent SB-ROCKET-NVMe4-1TB | Read Activity [%] | 0.515 |
| Sabrent SB-ROCKET-NVMe4-1TB | Write Activity [%] | 0.312 |
| Sabrent SB-ROCKET-NVMe4-1TB | Total Activity [%] | 0.746 |
| Sabrent SB-ROCKET-NVMe4-1TB | Life [%] | 93 |
| Sabrent SB-ROCKET-NVMe4-1TB | Available Spare [%] | 100 |
| Sabrent SB-ROCKET-NVMe4-1TB | Available Spare Threshold [%] | 5 |
| Sabrent SB-ROCKET-NVMe4-1TB | Percentage Used [%] | 7 |
| Sabrent SB-ROCKET-NVMe4-1TB | Power On Count [x] | 635 |
| Sabrent SB-ROCKET-NVMe4-1TB | Power On Hours [x] | 28578 |
| Sabrent SB-ROCKET-NVMe4-1TB | Data Read [GB] | 73147 |
| Sabrent SB-ROCKET-NVMe4-1TB | Data Written [GB] | 47288 |
| Sabrent SB-ROCKET-NVMe4-1TB | Free Space [GB] | 751.979 |
| Sabrent SB-ROCKET-NVMe4-1TB | Total Space [GB] | 1000.205 |
| Sabrent SB-ROCKET-NVMe4-1TB | Read Rate [MB/s] | 1.111 |
| Sabrent SB-ROCKET-NVMe4-1TB | Write Rate [MB/s] | 1.679 |
| Ethernet | Network Utilization [%] | 0.001 |
| vEthernet (Default Switch) | Network Utilization [%] | 0 |
| vEthernet (Default Switch) | Total UP [MB] | 0.182 |
| vEthernet (Default Switch) | Total DL [MB] | 0 |
| vEthernet (Default Switch) | Current UP rate [KB/s] | 0.01 |
| vEthernet (Default Switch) | Current DL rate [KB/s] | 0 |
