# How the rounds of a demo are measured

The heaviest round for the CPU is found once for a demo. Every demo test after that can take it. The design is in `superpowers/specs/2026-12-27-benchmark-first-design.md`, section 4.

## What happens

1. CS2 is opened once by `cs2-demo rounds`, with a copy of your settings. It waits, paused, before each round.
2. The recorder starts, the round is played from 3 seconds before the players can move, the recorder stops. While CS2 waits, the recording is read and saved. A stop costs at most the round that was playing.
3. Order: one short round to warm the PC up, the same round again as the reference, every other round of the demo, the reference, the rounds between them, the reference. Only one of these jumps goes back in the demo.
4. The five heaviest rounds are played until there are three playbacks of their heaviest seconds, first forwards and then backwards through the demo. Then every round is played again whose heaviest seconds stand out from the ones around them, because that can be another program. The reference is played again after every half of a match, and at the end.
5. A measurement that was stopped goes on where it was, as long as CS2, the driver and the settings are the same.

A match of 22 rounds takes about 45 to 50 minutes.

## How the numbers are made

- **CPU time of a second:** the average `MsCPUBusy` of its frames without the slowest 1 of 50. The 3 seconds after each jump and seconds that were not played whole are left out.
- **Drift:** each playback of the reference is compared with the usual one second by second. The middle of all these comparisons is how slow the PC was then. Between two references the change is taken as even.
- **Another program:** of two playbacks of a second the lower one is believed when they are far apart, of three or more the middle one. "Far" is four times what playbacks usually differ by on this PC, and at least 4 %. Otherwise it is the average, so a round does not win by running while the PC was cool.
- **Rank:** the heaviest 10 seconds in a row. Rounds that are closer to the first one of a rank than both errors together share this rank.
- **Error:** three times the usual difference between playbacks, divided by the root of their number. A round that was played once also gets what stands out in it.
- **Graphics card:** when it worked for 90 % of the time of a frame, it was the limit. A round with more than 3 such seconds in any 10 has no rank.

## Tried with a made-up PC

`src/Tests/MadeUpRounds.cs` plays made-up matches whose load is known. The PC gets 3 % slower with a time constant of 15 minutes, its clock changes by up to 1 %, and another program is in the way once in 45 seconds. Average of 24 matches of 22 rounds:

| Method | Like the true load | Repeats itself |
|---|--:|--:|
| As in the design: each round once, the five heaviest twice more | 0.90 | 0.84 |
| And every doubtful round again (this is used) | 0.985 | 0.977 |

The first line is why the method was changed: a round that was played only once cannot be told from one in which another program worked. This says that the method is steady. It does not say what CS2 costs.

## What is different in the copy of the settings

`GameSettings.ForRounds`. Your own files are never changed.

| Setting | Value | Why |
|---|---|---|
| `mat_vsync`, `r_low_latency` (Reflex), `fps_max` | off | `MsCPUBusy` is the time from the end of one Present to the start of the next, as the source code of PresentMon has it. Waiting between them would look like work. Names and values: the Steam guide "CS2 Options Menu" |
| Resolution | 1280 x 720, fullscreen | The graphics card must not be the limit |
| MSAA, CMAA, texture filtering, shader detail, ambient occlusion, HDR, FSR | off or lowest | Work for the graphics card. Valve does not say so, and no measurement of single settings was found, so this is an assumption |
| Shadows, dynamic shadows, particles, detail of models and textures | yours | They also cost the CPU |

A limit of the FPS or V-Sync that is set in the control panel of the graphics driver cannot be seen or turned off from here.

## What only the real CS2 can show

That `demo_gototick`, `demo_pause` and `demo_resume` work in a row as they do in the stand-in, how long a jump takes, that the last part of a demo is reached, and that two measurements on two days agree.
