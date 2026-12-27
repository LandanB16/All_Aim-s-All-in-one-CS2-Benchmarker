# Demos: the hardest moment, your own view, and videos

What was asked: find the player who owns the demo and show their view, suggest the demo that costs the most FPS, find the moment with the most grenades at
once and score it against the other rounds and the buys of both sides, use a site such as Leetify where it saves work, and record a demo with the own cfg
apart from the benchmark.

## What a demo tells (measured with csda 1.16.2 on a real Premier match on Mirage)

| Fact | Value |
|---|---|
| Reading a 60 MB demo | 1.5 s |
| Fire | burns 7.0 s. A smoke that opens within 150 units puts it out |
| Molotov into an open smoke | does not burn |
| Smoke | is gone 22 s after it opened. `grenadeProjectilesDestroy` has the exact tick |
| HE grenade | `heGrenadesExplode` is the explosion, the projectile is only destroyed 5 s later |
| Flashbang | every explosion is listed twice, so grenades are counted by `projectileId` |
| Bought grenades | `playersBuy` misses many of the CT side, so it is not used. The buys are the equipment values of the rounds |

## The score of a round

1. Every grenade is a time span with a weight: smoke 1, fire 1, HE 0.5 (1.5 s), flash 0.3 (1 s), decoy 0.1 (15 s). The weights are an estimate of what CS2 has to draw.
2. The load of a moment is the sum of the weights. The peak of a round is its highest load **while the watched player lives**, because CS2 shows somebody else afterwards.
3. Score = 75 % peak, compared with the best round of the match + 25 % buys, each side compared with its own best round. 100 is the best in both.
4. The automatic choice is the round with the highest score, less up to a fifth when the player dies early in the measured minute, so this
   only decides between rounds that are close.
5. The measured minute is moved so that it contains the peak and as much load as possible.

The choice from before, the longest full-buy round, stays available, because older results used it.

## Whose demo it is

In this order: the account that is signed in to Steam, another account that was used on this PC, the one who recorded a POV demo, the player who is in most
of the demos that were read (at least three, and in all but one of them). Otherwise nobody, and the player who lives longest is shown. The user can choose any player.

## The suggestion

Folders: desktop, downloads, CS2's `replays`, and the folders of CS Demo Manager. Demos are read one after another at low priority, only while the dialog is
open, and what was found is kept. They are ranked by the peak load of their best round. A demo that was already tested also shows its measured drop
(1 % low below the average).

## Leetify

The official API needs a personal key and has grenade totals per match, nothing per round. So it only decides which demos are read first, and names the
recent match with the most grenades per round, also when its demo is not on the PC. Rules of Leetify: the badge, "View on Leetify", nothing is stored.
The key is encrypted for the Windows user. Without a key nothing is sent.

## Recording

`csdm video --config-file`. CS Demo Manager installs HLAE and FFmpeg itself when they are missing. The own CS2 settings are used anyway; a cfg from
`csgo/cfg` and single commands can be added. CS2's video settings are copied before and put back after it, as in a test. It is a page of its own and
writes nothing into the results.

## Not chosen

- Reading Leetify's website: only its API is allowed.
- Weights from the recordings of the user: possible later, when there are enough measured demos.
