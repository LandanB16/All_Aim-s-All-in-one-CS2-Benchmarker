# CS Demo Manager and cs2-demo

- 2026-12-27 07:24, 3 tests each in the real CS2, in turns, run by the app's own engine

## Reading a demo

Two FACEIT demos of 272 and 320 MB, read by the analyzer of CS Demo Manager 3.21.1 and by cs2-demo, compared through the app's `DemoMatch`: identical. The round, start tick, player, view ticks and `userId` that the app chooses are the same in 44 of 44 cases (every player and none, both ways to choose). Time: 2.4 and 2.2 s, ours 2.5 and 2.2 s. Size of the result: 5 MB, ours 0.2 MB.

## Playing a part

- Start: asked for tick 65,038, CS2 said "Demo Skipping finished at tick 65038".
- End: 12 ms (less than one tick) from the calculated time.
- View: seen on a picture, the chosen player. In all tests below the app's own check of the start tick, round and player was the same for both.
- `gameinfo.gi` and the folder of CS2 are not changed at any time.

## Scores (D12)

The runs in turns, FPS average, 1 % low, frames over 5 ms:

| Test | CS Demo Manager | cs2-demo |
|---|---|---|
| 1 | 333.5, 112.3, 1,766 | 382.4, 243.7, 13 |
| 2 | 324.1, 128.1, 2,131 | 382.4, 245.4, 10 |
| 3 | 396.8, 224.2, 19 | 381.5, 241.5, 14 |

The runs of the original differ by 21 % from each other, ours by 0.2 %. The usual frame (median) is the same within 0.2 %. So the 3 % cannot be met. Against the best run of the original ours is 3.9 % lower; why is not known. Results of the two are marked, and the app names the player as a difference when they are compared.

Both used the settings of CS Demo Manager's CS2, which differ from the user's: `fps_max` 400, 4x MSAA, medium shadows and textures.

`remotecache.vdf` (D10) is the list of Steam's cloud with the times of its files. CS2 and Steam change it at every start of the game.

## Result per line

| # | Item | Allowed | Against the original | Against the referee |
|---|---|---|---|---|
| D2 | StartTick | same | pass (1 of 1) |  |
| D2 | Round | same | pass (1 of 1) |  |
| D6 | Player | same | pass (1 of 1) |  |
| D6 | Pov | same | pass (1 of 1) |  |
| D8 | Resolution | same | pass (1 of 1) |  |
| D2 | Seconds | same | pass (1 of 1) |  |
| D12 | AvgFps, mean of 3; the runs of the original differ by 20.685 % | 3 % | **fail** (0 of 1) |  |
| D12 | P1Fps, mean of 3; the runs of the original differ by 79.5 % | 5 % | **fail** (0 of 1) |  |
| D12 | Low1, mean of 3; the runs of the original differ by 72.256 % | 10 % | **fail** (0 of 1) |  |
| D12 | MedianMs, mean of 3; the runs of the original differ by 1.87 % | 3 % | pass (1 of 1) |  |
| D12 | CpuBusyMs, mean of 3; the runs of the original differ by 20.264 % | 3 % | **fail** (0 of 1) |  |
| D12 | GpuBusyMs, mean of 3; the runs of the original differ by 1.43 % | 3 % | pass (1 of 1) |  |
| D12 | LatencyMs, mean of 3; the runs of the original differ by 16.635 % | 5 % | **fail** (0 of 1) |  |
| D10 | Files that are different afterwards | none | **fail** (0 of 1) |  |

## Run 1

| # | Item | Original | Ours | Referee | Result |
|---|---|---|---|---|---|
| D2 | StartTick | 44967 | 44967 |  | pass |
| D2 | Round | 7 | 7 |  | pass |
| D6 | Player | All_Aim | All_Aim |  | pass |
| D6 | Pov | own | own |  | pass |
| D8 | Resolution | 1280x720 | 1280x720 |  | pass |
| D2 | Seconds | 60 | 60 |  | pass |
| D12 | AvgFps, mean of 3; the runs of the original differ by 20.685 % | 351.467 | 382.1 |  | fail |
| D12 | P1Fps, mean of 3; the runs of the original differ by 79.5 % | 169.433 | 274.7 |  | fail |
| D12 | Low1, mean of 3; the runs of the original differ by 72.256 % | 154.867 | 243.533 |  | fail |
| D12 | MedianMs, mean of 3; the runs of the original differ by 1.87 % | 2.514 | 2.51 |  | pass |
| D12 | CpuBusyMs, mean of 3; the runs of the original differ by 20.264 % | 2.808 | 2.556 |  | fail |
| D12 | GpuBusyMs, mean of 3; the runs of the original differ by 1.43 % | 1.748 | 1.754 |  | pass |
| D12 | LatencyMs, mean of 3; the runs of the original differ by 16.635 % | 5.29 | 4.83 |  | fail |
| D10 | Files that are different afterwards |  | remotecache.vdf |  | fail |
