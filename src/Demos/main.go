// cs2-demo reads a CS2 demo and writes what CS2 Benchmark needs to know about it: players, rounds, kills and grenades.
// The demo itself is read by cs-demo-analyzer (MIT, https://github.com/akiver/cs-demo-analyzer), the library behind CS Demo
// Manager. The names of the fields are the same as there, so the app reads the output of both. Lists that the app only uses to
// see who took part in a round are cut down to that, which makes the file about a tenth as large.
package main

import (
	"bufio"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"os"
	"strconv"

	"github.com/akiver/cs-demo-analyzer/pkg/api"
)

const help = `Reads a CS2 demo, plays parts of it in CS2, or opens it there to watch.

  cs2-demo read --demo C:\Demos\match.dem --output C:\Demos\match.json
  cs2-demo play --demo C:\Demos\match.dem --from 64000 --to 68000 --player 8
  cs2-demo watch --demo C:\Demos\match.dem --from 64000 --to 180000
  cs2-demo rounds --demo C:\Demos\match.dem --part 64000:68000:64192:8 --part 70000:74000

read writes the teams, players, rounds, kills and grenades as JSON.
  --demo FILE        the demo
  --output FILE      where the JSON goes. Without it, it is written to the console

play starts CS2 with -insecure, plays the part and closes the game. Steam has to run, and CS2 must be closed.
  --demo FILE        the demo
  --from TICK        where the playback begins
  --to TICK          where the game closes
  --player USERID    from whose view, as "userId" in the JSON. Without it, CS2 chooses
  --view TICK        look for this player again at this tick, for example when a round begins. Can be repeated
  --width, --height  fullscreen at this size. Without them, as in the settings
  --settings FOLDER  the folder whose "cfg" holds the settings of CS2 for this. Without it, those of the user
  --rate N           ticks in a second, 64 without it
  --load SECONDS     how long CS2 may take to start and to load the demo, 120 without it
  --game FILE        where cs2.exe is. Without it, Steam is asked

watch leaves the game open. It opens in the display mode of its settings, because CS2 has no option for Fullscreen Windowed.
  --start TICK       where the demo begins to play. Everything from --from to --to can still be reached
It takes these lines while it runs, and says "at TICK" after each jump: goto TICK, pause, resume, speed N, view (look for the
player again), quit.

rounds starts CS2 once and plays several parts, to measure them. It says "part N tick T clock C" when a part begins and
"part N end tick T clock C" when it ends. C is the performance counter of Windows in milliseconds, which is also the time in
the recordings of PresentMon. A part begins only when CS2 has reached its tick.
  --part FROM:TO:VIEW:PLAYER  can be repeated. At the tick VIEW the player PLAYER is looked for again. The last two can be left out
  --jump SECONDS              how long a jump in the demo may take, 60 without it
  --to TICK                   the last tick that is needed. Without --part, each part is said while the game runs: the line
                              "part FROM:TO:VIEW:PLAYER" jumps there and waits, it answers "part N ready tick T", and "go" plays it.
                              "skip" ends it early, and "quit" closes the game
The others are the same as those of play.
`

type player struct {
	Name   string `json:"name"`
	UserID int    `json:"userId"`
}

// The names are the clan names of the server at the end of the demo. "Team A" and "Team B" say that it had none.
type team struct {
	Name  string `json:"name"`
	Score int    `json:"score"`
}

type round struct {
	Number              int    `json:"number"`
	FreezeTimeEndTick   int    `json:"freezeTimeEndTick"`
	EndTick             int    `json:"endTick"`
	TeamASide           int    `json:"teamASide"`
	TeamAEquipmentValue int    `json:"teamAEquipmentValue"`
	TeamBEquipmentValue int    `json:"teamBEquipmentValue"`
	TeamAEconomyType    string `json:"teamAEconomyType"`
	TeamBEconomyType    string `json:"teamBEconomyType"`
	ShotsPerSecond      []int  `json:"shotsPerSecond,omitempty"` // from when the players can move until the last one
}

type kill struct {
	Round    int    `json:"roundNumber"`
	Tick     int    `json:"tick"`
	Killer   string `json:"killerSteamId"`
	Victim   string `json:"victimSteamId"`
	Assister string `json:"assisterSteamId"`
}

// somebody did something in a round
type trace map[string]any

type grenade struct {
	Round      int     `json:"roundNumber"`
	Tick       int     `json:"tick"`
	Projectile string  `json:"projectileId"`
	Name       string  `json:"grenadeName,omitempty"`
	Thrower    string  `json:"throwerSteamId,omitempty"`
	X          float64 `json:"x"`
	Y          float64 `json:"y"`
	Z          float64 `json:"z"`
}

type match struct {
	Game              string            `json:"game"`
	MapName           string            `json:"mapName"`
	TickRate          float64           `json:"tickrate"`
	TickCount         int               `json:"tickCount"`
	Type              string            `json:"type"`
	ClientName        string            `json:"clientName"`
	TeamA             team              `json:"teamA"`
	TeamB             team              `json:"teamB"`
	Players           map[string]player `json:"players"`
	Rounds            []round           `json:"rounds"`
	Kills             []kill            `json:"kills"`
	PlayerEconomies   []trace           `json:"playerEconomies"`
	Shots             []trace           `json:"shots"`
	Damages           []trace           `json:"damages"`
	PlayersBuy        []trace           `json:"playersBuy"`
	PlayersFlashed    []trace           `json:"playersFlashed"`
	SmokesStart       []grenade         `json:"smokesStart"`
	HeGrenadesExplode []grenade         `json:"heGrenadesExplode"`
	FlashbangsExplode []grenade         `json:"flashbangsExplode"`
	DecoysStart       []grenade         `json:"decoysStart"`
	Destroyed         []grenade         `json:"grenadeProjectilesDestroy"`
}

// a Steam ID is too large for the numbers of JSON
func id(steamID uint64) string { return strconv.FormatUint(steamID, 10) }

// once collects who left a trace in which round. One entry for each is enough.
type once struct {
	seen map[string]bool
	list []trace
}

func (o *once) add(roundNumber int, names []string, ids ...uint64) {
	key := strconv.Itoa(roundNumber)
	entry := trace{"roundNumber": roundNumber}
	for i, steamID := range ids {
		key += "|" + id(steamID)
		entry[names[i]] = id(steamID)
	}
	if o.seen == nil {
		o.seen = map[string]bool{}
	}
	if !o.seen[key] {
		o.seen[key] = true
		o.list = append(o.list, entry)
	}
}

func shorten(m *api.Match) match {
	s := match{Game: string(m.Game), MapName: m.MapName, TickRate: m.TickRate, TickCount: m.TickCount, Type: string(m.Type), ClientName: m.ClientName, Players: map[string]player{}}
	if m.TeamA != nil && m.TeamB != nil {
		s.TeamA, s.TeamB = team{m.TeamA.Name, m.TeamA.Score}, team{m.TeamB.Name, m.TeamB.Score}
	}
	for steamID, p := range m.PlayersBySteamID {
		s.Players[id(steamID)] = player{Name: p.Name, UserID: p.UserID}
	}
	shotsOf := map[int][]int{}
	for _, e := range m.Shots {
		shotsOf[e.RoundNumber] = append(shotsOf[e.RoundNumber], e.Tick)
	}
	for _, r := range m.Rounds {
		var perSecond []int
		for _, tick := range shotsOf[r.Number] {
			if tick < r.FreezeTimeEndTick || tick >= r.EndTick || m.TickRate <= 0 {
				continue
			}
			second := int(float64(tick-r.FreezeTimeEndTick) / m.TickRate)
			for len(perSecond) <= second {
				perSecond = append(perSecond, 0)
			}
			perSecond[second]++
		}
		s.Rounds = append(s.Rounds, round{r.Number, r.FreezeTimeEndTick, r.EndTick, int(r.TeamASide), r.TeamAEquipmentValue, r.TeamBEquipmentValue, string(r.TeamAEconomyType), string(r.TeamBEconomyType), perSecond})
	}
	for _, k := range m.Kills {
		s.Kills = append(s.Kills, kill{k.RoundNumber, k.Tick, id(k.KillerSteamID64), id(k.VictimSteamID64), id(k.AssisterSteamID64)})
	}
	var economies, shots, damages, buys, flashed once
	for _, e := range m.PlayerEconomies {
		economies.add(e.RoundNumber, []string{"steamId"}, e.SteamID64)
	}
	for _, e := range m.Shots {
		shots.add(e.RoundNumber, []string{"playerSteamId"}, e.PlayerSteamID64)
	}
	for _, e := range m.Damages {
		damages.add(e.RoundNumber, []string{"attackerSteamId", "victimSteamId"}, e.AttackerSteamID64, e.VictimSteamID64)
	}
	for _, e := range m.PlayersBuy {
		buys.add(e.RoundNumber, []string{"playerSteamId"}, e.PlayerSteamID64)
	}
	for _, e := range m.PlayersFlashed {
		flashed.add(e.RoundNumber, []string{"flashedSteamId", "flasherSteamId"}, e.FlashedSteamID64, e.FlasherSteamID64)
	}
	s.PlayerEconomies, s.Shots, s.Damages, s.PlayersBuy, s.PlayersFlashed = economies.list, shots.list, damages.list, buys.list, flashed.list
	for _, e := range m.SmokesStart {
		s.SmokesStart = append(s.SmokesStart, grenade{Round: e.RoundNumber, Tick: e.Tick, Projectile: e.ProjectileID, X: e.X, Y: e.Y, Z: e.Z})
	}
	for _, e := range m.HeGrenadesExplode {
		s.HeGrenadesExplode = append(s.HeGrenadesExplode, grenade{Round: e.RoundNumber, Tick: e.Tick, Projectile: e.ProjectileID, X: e.X, Y: e.Y, Z: e.Z})
	}
	for _, e := range m.FlashbangsExplode {
		s.FlashbangsExplode = append(s.FlashbangsExplode, grenade{Round: e.RoundNumber, Tick: e.Tick, Projectile: e.ProjectileID, X: e.X, Y: e.Y, Z: e.Z})
	}
	for _, e := range m.DecoysStart {
		s.DecoysStart = append(s.DecoysStart, grenade{Round: e.RoundNumber, Tick: e.Tick, Projectile: e.ProjectileID, X: e.X, Y: e.Y, Z: e.Z})
	}
	for _, e := range m.GrenadeProjectilesDestroy {
		s.Destroyed = append(s.Destroyed, grenade{e.RoundNumber, e.Tick, e.ProjectileID, string(e.GrenadeName), id(e.ThrowerSteamID64), e.X, e.Y, e.Z})
	}
	return s
}

func read(demo, output string) error {
	if demo == "" {
		return errors.New("--demo is missing")
	}
	m, err := api.AnalyzeDemo(demo, api.AnalyzeDemoOptions{})
	if err != nil {
		return err
	}
	file := os.Stdout
	if output != "" {
		if file, err = os.Create(output); err != nil {
			return err
		}
	}
	w := bufio.NewWriterSize(file, 1<<20)
	err = json.NewEncoder(w).Encode(shorten(m))
	if err == nil {
		err = w.Flush()
	}
	if output != "" {
		if closed := file.Close(); err == nil {
			err = closed
		}
		if err != nil {
			os.Remove(output) // half a file would look like a whole one
		}
	}
	return err
}

func readCommand(args []string) error {
	flags := flag.NewFlagSet("read", flag.ExitOnError)
	flags.Usage = func() { fmt.Fprint(os.Stderr, help) }
	demo, output := flags.String("demo", "", ""), flags.String("output", "", "")
	flags.Parse(args)
	return read(*demo, *output)
}

func main() {
	commands := map[string]func([]string) error{"read": readCommand, "play": playCommand, "watch": watchCommand, "rounds": roundsCommand}
	if len(os.Args) < 2 || os.Args[1] == "--help" || os.Args[1] == "-h" {
		fmt.Print(help)
		return
	}
	run := commands[os.Args[1]]
	if run == nil {
		fmt.Fprint(os.Stderr, help)
		os.Exit(2)
	}
	if err := run(os.Args[2:]); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
