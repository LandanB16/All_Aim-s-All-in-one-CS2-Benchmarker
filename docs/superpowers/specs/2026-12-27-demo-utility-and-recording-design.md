# Demos: the hardest moment, your own view, and videos

What was asked: find the player who owns the demo and show their view, suggest the demo that costs the most FPS, find the moment with the most grenades at
once and score it against the other rounds and the buys of both sides, use a site such as Leetify where it saves work, and record a demo with the own cfg
apart from the benchmark.

## What a demo tells (measured with csda 1.16.2 on a real Premier match on Mirage)

| Fact | Value |
|---|---|
| Reading a 60 MB demo | 1.5 s |
| Fire | a Molotov burns 7.0 s, an incendiary 5.5 s (since May 2024; in the test demos of the analyzer from build 10072 on, nobody is hurt by one after 4.8 s, by a Molotov until 6.8 s). A smoke that opens within 150 units puts it out |
| Molotov into an open smoke | does not burn |
| Smoke | is gone 22 s after it opened. `grenadeProjectilesDestroy` has the exact tick |
| HE grenade | `heGrenadesExplode` is the explosion, the projectile is only destroyed 5 s later |
| Flashbang | every explosion is listed twice, so grenades are counted by `projectileId` |
| Who is in a round | `playerEconomies` lists who bought. Who has left never dies any more, so rounds and views without the player are left out. Who leaves during the time to buy is still in that list, so a player who does nothing in the round and is not in the next one was not there |
| Bought grenades | `playersBuy` misses many of the CT side, so it is not used. The buys are the equipment values of the rounds |

## The score of a round

1. Every grenade is a time span with a weight: smoke 1, fire 1, HE 0.5 (1.5 s), flash 0.3 (1 s), decoy 0.1 (15 s). The weights are an estimate of what CS2 has to draw.
2. The load of a moment is the sum of the weights. The peak of a round is its highest load **while the watched player lives**, because CS2 shows somebody else afterwards.
3. Score = 75 % peak, compared with the best round of the match + 25 % buys, each side compared with its own best round. 100 is the best in both.
4. The automatic choice is the round with the highest score, less up to a fifth when the player does not see the whole measured minute (after a death CS2 shows
   somebody else, and after the round not much happens), so this only decides between rounds that are close. When the player sees less than half of the minute,
   the round loses much more. Of two equal rounds, the one with the higher peak is taken. When it is not the round with the highest score, the window says why.
5. The measured minute is moved so that it contains the peak and as much load as possible. It only goes on after the end of a round when the round is short or
   the peak is very late.
6. A death counts whenever it comes in the measured minute. The kill that ends a round has the same tick as its end, and some die in the seconds after it.
7. When the playback begins before the round, the player can still be dead from the round before, and CS2 is told only at the start whom to show. So the test tells
   it once more, three seconds before the players can move and when the measuring begins earlier than that, with the two commands that CS Demo Manager uses (`spec_mode 1`, `spec_player <userId + 1>`).
8. The test takes the player and the round that the window shows, and looks for them itself only when the demo was not read yet.
9. A set can only be compared with one of the same demo, round, player and resolution. So the app remembers what the last demo test measured, also after a restart,
   and says when something else is chosen. One button chooses it again. A test that was stopped before its first run was finished is not remembered.
10. The command to quit comes half a second before the demo ends, because CS2 can jump over some ticks. A demo that is too short for a test is refused.

The choice from before, the longest full-buy round, stays available, because older results used it.

## Whose demo it is

In this order: the Steam account that was used last, another account that was used on this PC, the one who recorded a POV demo, the player who is in most
of the demos that were read (at least three, and in all but one of them). Who only watched the match has no view in it. Otherwise nobody, and the player who lives longest is shown. The user can choose any player.

## The suggestion

Folders: desktop, downloads, CS2's `replays`, and the folders of CS Demo Manager. Demos are read one after another at low priority, only while the dialog is
open, and what was found is kept. They are ranked by the peak load of their best round. A demo that was already tested also shows its measured drop
(1 % low below the average).

CS2 cannot play a demo from a folder with other signs than plain Latin letters in its path. Such a demo is not read and not suggested; the window says that it has to
be moved or renamed first. A demo of CS:GO is refused from its first bytes. While the user is in the list, the rows keep their places, though more demos are read.

## Leetify

The official API needs a personal key and has grenade totals per match, nothing per round. So it only decides which demos are read first, and names the
recent match with the most grenades per round, also when its demo is not on the PC. Rules of Leetify: the badge, "View on Leetify", nothing is stored.
The key is encrypted for the Windows user. Without a key nothing is sent.

## Recording

`csdm video --config-file`. It is a page of its own and writes nothing into the results. CS Demo Manager installs HLAE and FFmpeg itself when they are missing.
What its source says (3.21.1), and what the app does about it:

| Fact | What the app does |
|---|---|
| CS2 is started with `USRLOCALCSGO` = `%USERPROFILE%\.csdm\cfg`, so the own settings of the user are not used | The graphics settings (`cs2_video.txt`) are copied there with the size of the video. Crosshair, viewmodel, HUD and volumes are read from `cs2_user_convars_0_slot0.vcfg` and `cs2_machine_convars.vcfg` and given as console commands. Only known names and plain values are taken |
| The commands of a part run after those of CS Demo Manager | Order: own settings, cfg file, the commands that CS Demo Manager needs once more, the commands of the user |
| The film lands in `<folder>\<random name>\sequence-1-tick-A-to-B.<type>`, several parts in `<name>.<type>` | It is made in a folder of its own and then moved to `<folder>\<name>`. An older video is never replaced |
| The exit code is 1 after an error, and half a film can be left | Only exit code 0 without its error line counts. The line after "Error while generating the video" is the reason |
| The standard file type is AVI with MP3 | MP4 with AAC, unless the user chose something else there |
| "CS" writes every picture as a file (about 370 MB for each second of 1080p60), "HLAE" writes the video at once | HLAE is the standard. CS2 itself can be chosen, with the space it needs, and is refused when there is too little |
| It deletes all of `csgo\movie` and `csgo\csdm\movie` before and after a recording by CS2 itself, and all of `csgo\csdm` after every recording | Refused as long as there are files in them, so that nobody loses own recordings |
| A part has a list of cameras, and CS2 stays with another player after a death | One camera for each round that the player is in, three seconds before the players can move |
| Its queue records older videos first | Refused while there are other videos in it |
| Who ends its command ends the recording, and it closes every CS2 | "Do not start CS2 before the video is ready" |
| Nothing is said while CS2 records | A clock runs. When nothing is written for five minutes, the recording ends with a reason |
| CS2 is told to quit 64 ticks after the last part | The last part ends 80 ticks (1.25 s) before the demo does, because CS2 can jump over some ticks |
| Its plugin stays in `csgo\csdm`, with a line in `gameinfo.gi`, when a recording does not end normally | It is removed after every recording and at every start of the app, while CS2 is closed: only its own line, its backup and its program. It is tried for up to 20 s, because CS2 may still be closing. Pictures beside it are never deleted then, and a plugin that was added in the last five minutes is left alone, because the user may be working with CS Demo Manager itself |
| A film counts as done when CS2 was closed too early | The real length of the file is read, and the page says when it is shorter than planned |
| The `video` command never updates HLAE, and an update of CS2 often breaks it | The message says where CS Demo Manager updates it |
| After an error of HLAE, CS2 stays open | CS2 is closed, so that the next try works at once |
| It can start a CS2 that the user chose in its settings | The plugin and the pictures are looked for in that folder too |

CS2 saves all its settings when it closes. So `cs2_video.txt` of Steam and the whole settings folder of CS Demo Manager's CS2 are copied before the recording. They
come back as soon as CS2 is closed, or at the next start after a crash or a power cut. The settings of the user themselves (`730\local\cfg` and `730\remote`, which Steam
keeps in its cloud) are copied as well, for a demo test too, and only files that were changed are written back. This copy is made when CS2 has just started: Steam has brought
newer settings from another PC by then, and CS2 has written nothing yet. After a crash, settings that were changed more than six hours later stay as they are. While the
recording of a window that is gone still goes on, nothing is put back or deleted. The PC does not sleep during a recording. Where the unfinished files are is kept too: at the next start, a finished film
is moved to its place and the rest is deleted. A finished film that cannot be moved stays where it is, and the message names it.
When its folder is still not there at the next start, the film goes into the usual video folder, so that it never blocks the next recording.

## Not chosen

- Reading Leetify's website: only its API is allowed.
- Weights from the recordings of the user: possible later, when there are enough measured demos.
