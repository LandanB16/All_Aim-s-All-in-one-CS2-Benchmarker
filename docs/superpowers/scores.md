# Scores

Each step is scored from 1 to 10 by an agent that did not write it. Under 7 it is improved and scored again. 7 means good enough to ship at a serious software company.

| Step | Round | Score | Why |
|---|---|---|---|
| 1. Calculations | 1 | **6** | A graph calculation could run forever, a damaged file kept a run from opening, a name could be used twice after its folder was deleted |
| | 2 | **7** | All fixed. Three small leftovers, fixed afterwards |
| 2. Engine | 1 | **5** | CS2 would have inherited a low priority in the demo test, its video settings did not come back after a power cut, nothing showed that a test was running |
| | 2 | **6** | All of that fixed. New: video settings that the player has made read-only would have blocked every later test |
| | 3 | **8** | "Good enough to ship", after one real run on the owner's PC. Four small leftovers, fixed afterwards |
| 3. Theme and window | 3 | **8.3** | Its open points are fixed since: message bar with a row and a sign of its own, "Better: ..." on its own line in Compare, shorter hints |
| 4. Graphs | 3 | **7** | Its open points are fixed since: automatic stutter limit, shades that stay, keyboard focus, contrast of own colors, double-click near the edge |
| Error handling (whole app) | latest | **7** | |
| Bug review (whole app) | latest | **7** | |
| 5. Background | latest | **8** | |
| 6. Demo test: its options | 1 | **6** | The last option was out of sight, and errors looked like hints |
| | 2 | **6** | Start could be pressed without a demo, and nothing helped when CS Demo Manager was missing |
| | 3 | **6** | Demo, player and round were forgotten at a restart, so a test before and one after a new driver could not be compared |
| | 4 | **7** | It remembers the last test and offers it again. Fixed afterwards: a stopped test no longer counts as the last one, and the Dust2 resolution and the number of runs are remembered too |
| 7. "Suggest a demo" | 1 | **5** | A click on a round did nothing, and the reason for the suggestion was hidden |
| | 2 | **6** | Some texts became untrue after a choice, and a damaged demo could be chosen |
| | 3 | **6** | It suggested demos from folders that CS2 cannot play from |
| | 4 | **7** | Such a demo has to be moved or renamed first, and there is a page for "no demos". Fixed afterwards: the list is read again when the user comes back from the folder, and a damaged demo comes with advice |
| 8. Record page | 1 | **5** | No warning that it takes the PC, no progress in the longest step, some false texts |
| | 2, 3 | **7**, **7** | Every state is there with a clear next step |
| | 4 | **8** | It also says when a video is shorter than planned. Fixed afterwards: what other pages say about such a video |
| 9. Calculations of the demo part | 1 | **6** | Players who had left counted as survivors |
| | 2 | **5** | Incendiaries burned too long, which changed 21 of 115 choices |
| | 3, 4 | **8**, **9** | Calculated once more from the raw data of 19 real demos, with the same result for all 212 choices |
| 10. Choice of the round | 1 to 3 | **6**, **6**, **6** | It said "you die" about others, could measure another round than it showed, did not always show the player, and missed deaths at the end of a round |
| | 4, 5 | **8**, **8** | It holds up in 207 of 212 choices, and the rest is fixed since. It says why it did not take the highest score |
| 11. Recording engine | 1 | **5** | A failed video was called ready, and the own crosshair and HUD were not used |
| | 2 | **5** | A finished video was deleted when it could not be moved, and "the whole match" lost the player after a death |
| | 3 | **6** | After an error of HLAE, CS2 stayed open. The plugin of CS Demo Manager could stay in CS2 |
| | 4 | **7** | Nothing that keeps it from being used, but many smaller points |
| | 5 | **6** | One of the fixes for them could delete the pictures of a video that CS Demo Manager was still making |
| | 6 | **8** | A recording that still runs is never touched, `gameinfo.gi` is replaced in one step, and the settings of the user are copied when CS2 has just started. Four small leftovers, three of them fixed afterwards |
| 12. Error handling of the demo part | 1 to 4 | **7**, **6**, **7**, **7** | A demo that could not be read did not stop Start, and the real reason of a failure could be cut off |
| | 5 | **6** | The same deleted pictures, and wrong advice when CS2 was closed by hand |
| | 6 | **8** | Fixed afterwards: after a crash, settings that the user has changed much later stay as they are |

The reviewers had only stand-ins and the source of CS Demo Manager. Afterwards, on December 27, 2026, the owner went through a test plan on their own PC with the real CS2 and reported that all of it works: a Dust2 test, a demo test, a video with HLAE and one with CS2 itself, and the settings of CS2 afterwards. Leetify with a real key was not part of that plan.
