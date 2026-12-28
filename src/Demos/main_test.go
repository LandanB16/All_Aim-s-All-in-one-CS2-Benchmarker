package main

import (
	"bytes"
	"encoding/json"
	"os"
	"os/exec"
	"path/filepath"
	"reflect"
	"strings"
	"testing"
	"time"

	"github.com/akiver/cs-demo-analyzer/pkg/api"
	"github.com/akiver/cs-demo-analyzer/pkg/api/constants"
)

// asProgram lets the test program play the part of cs2-demo, so its messages and codes can be tested without another build.
const asProgram = "CS2DEMO_AS_PROGRAM"

func TestMain(m *testing.M) {
	if os.Getenv(asProgram) != "" {
		main()
		return
	}
	os.Exit(m.Run())
}

const me, other = 76561190000000201, 76561190000000202

// The app reads the same file in DemoTests.cs, so both agree about what is written.
func TestAMatchIsCutDownToWhatTheAppNeeds(t *testing.T) {
	m := &api.Match{Game: constants.CS2, MapName: "de_test", TickRate: 64, TickCount: 14000, Type: constants.DemoTypePOV, ClientName: "me", ServerName: "not needed", TeamA: &api.Team{Name: "FURIA", Letter: "A", Score: 1}, TeamB: &api.Team{Name: "Natus Vincere", Letter: "B", Score: 1}}
	m.PlayersBySteamID = map[uint64]*api.Player{me: {Name: "me", UserID: 4}, other: {Name: "J\u00fcrgen <3"}}
	m.Rounds = []*api.Round{
		{Number: 1, StartTick: 1, FreezeTimeEndTick: 640, EndTick: 6400, TeamASide: 3, TeamBSide: 2, TeamAEquipmentValue: 4000, TeamBEquipmentValue: 27950, TeamAEconomyType: constants.EconomyTypePistol, TeamBEconomyType: constants.EconomyTypeFull},
		{Number: 2, FreezeTimeEndTick: 7000, EndTick: 13000, TeamASide: 2, TeamBSide: 3, TeamAEquipmentValue: 5, TeamBEquipmentValue: 6, TeamAEconomyType: constants.EconomyTypeEco, TeamBEconomyType: constants.EconomyTypeForceBuy},
	}
	m.Kills = []*api.Kill{{RoundNumber: 1, Tick: 3000, KillerSteamID64: me, VictimSteamID64: other}}
	m.PlayerEconomies = []*api.PlayerEconomy{{RoundNumber: 1, SteamID64: me}, {RoundNumber: 1, SteamID64: other}, {RoundNumber: 2, SteamID64: me}}
	for i := range 50 { // one is enough to see who was there
		m.Shots = append(m.Shots, &api.Shot{RoundNumber: 1 + i/25, Tick: 600 + 4*i, PlayerSteamID64: me}) // the first ten come before the players can move
		m.Damages = append(m.Damages, &api.Damage{RoundNumber: 1, Tick: i, AttackerSteamID64: me + uint64(i%2), VictimSteamID64: other - uint64(i%2)})
	}
	m.PlayersBuy = []*api.PlayerBuy{{RoundNumber: 2, PlayerSteamID64: me}, {RoundNumber: 2, PlayerSteamID64: me}}
	m.PlayersFlashed = []*api.PlayerFlashed{{RoundNumber: 1, FlashedSteamID64: other, FlasherSteamID64: me}}
	m.SmokesStart = []*api.SmokeStart{{RoundNumber: 1, Tick: 1000, ProjectileID: "s1", X: 1.5, Y: -2, Z: 64, ThrowerSteamID64: me}}
	m.HeGrenadesExplode = []*api.HeGrenadeExplode{{RoundNumber: 1, Tick: 1100, ProjectileID: "h1", X: 1, Y: 2, Z: 3}}
	m.FlashbangsExplode = []*api.FlashbangExplode{{RoundNumber: 2, Tick: 8000, ProjectileID: "f1", X: 4, Y: 5, Z: 6}}
	m.GrenadeProjectilesDestroy = []*api.GrenadeProjectileDestroy{
		{RoundNumber: 1, Tick: 2000, ProjectileID: "s1", GrenadeName: constants.WeaponSmoke, ThrowerSteamID64: me, X: 1.5, Y: -2, Z: 64},
		{RoundNumber: 1, Tick: 1200, ProjectileID: "m1", GrenadeName: constants.WeaponMolotov, ThrowerSteamID64: other, X: 900},
	}
	written, err := json.Marshal(shorten(m))
	if err != nil {
		t.Fatal(err)
	}
	file, err := os.ReadFile("../Tests/Data/own-demo.json")
	if err != nil {
		t.Fatal(err)
	}
	var got, want map[string]any
	if err := json.Unmarshal(written, &got); err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(file, &want); err != nil {
		t.Fatal(err)
	}
	for key := range want {
		if !reflect.DeepEqual(got[key], want[key]) {
			t.Errorf("%s is %v instead of %v", key, got[key], want[key])
		}
	}
	if len(got) != len(want) {
		t.Errorf("there are %d lists instead of %d", len(got), len(want))
	}
}

func run(t *testing.T, args ...string) (code int, output, problem string) {
	c := exec.Command(os.Args[0], args...)
	c.Env = append(os.Environ(), asProgram+"=1")
	var out, errs bytes.Buffer
	c.Stdout, c.Stderr = &out, &errs
	if err := c.Start(); err != nil {
		t.Fatal(err)
	}
	stop := time.AfterFunc(20*time.Second, func() { c.Process.Kill() })
	defer stop.Stop()
	c.Wait()
	return c.ProcessState.ExitCode(), out.String(), errs.String()
}

// Nothing is started here: each of these is wrong before cs2-demo looks for the game. No demo of this test exists.
func TestWrongOptionsAreExplainedInOneLine(t *testing.T) {
	none := filepath.Join(t.TempDir(), "none.dem")
	part := []string{"play", "--demo", none, "--from", "100", "--to", "200"}
	with := func(more ...string) []string { return append(append([]string{}, part...), more...) }
	for _, c := range []struct {
		args []string
		want string
	}{
		{[]string{"read"}, "--demo is missing"},
		{[]string{"read", "--demo", none, "--output", none + ".json"}, "none.dem"},
		{[]string{"play"}, "--demo, --from and --to are needed"},
		{[]string{"play", "--demo", none, "--from", "200", "--to", "200"}, "the part has to end after it begins"},
		{with("--demo", `C:\Demos\a;b.dem`), "CS2 cannot play a demo with such a name"},
		{with("--rate", "0"), "--rate must be more than 0"},
		{with(), "none.dem"},
		// everything that the app gives it is known
		{with("--rate", "64", "--game", none+".exe", "--settings", none, "--width", "1920", "--height", "1080", "--player", "0", "--view", "120", "--view", "130"), "none.dem"},
	} {
		code, output, problem := run(t, c.args...)
		if code != 1 || output != "" || strings.Count(problem, "\n") != 1 || !strings.HasSuffix(problem, "\n") || !strings.Contains(problem, c.want) {
			t.Errorf("%q ended with %d, %q and %q", c.args, code, output, problem)
		}
	}
	if _, err := os.Stat(none + ".json"); err == nil {
		t.Error("a file was written for a demo that is not there")
	}
}

func TestUnknownOptionsShowTheHelp(t *testing.T) {
	for _, args := range [][]string{{"record"}, {"read", "--nonsense"}, {"play", "--view", "soon"}, {"play", "--from", "x"}} {
		if code, _, problem := run(t, args...); code != 2 || !strings.HasSuffix(problem, help) {
			t.Errorf("%q ended with %d and %q", args, code, problem)
		}
	}
	if code, output, problem := run(t, "--help"); code != 0 || output != help || problem != "" {
		t.Errorf("the help ended with %d and %q", code, problem)
	}
}

// CS2 writes this file into its own folder. What was there before comes back, and otherwise nothing stays.
func TestTheReportOfTheGameIsPutBack(t *testing.T) {
	game := filepath.Join(t.TempDir(), "game", "bin", "win64", "cs2.exe")
	file := filepath.Join(filepath.Dir(game), "..", "..", "csgo", report)
	os.MkdirAll(filepath.Dir(file), 0o755)
	restore := keepReport(game)
	os.WriteFile(file, []byte("new"), 0o644)
	restore()
	if _, err := os.Stat(file); err == nil {
		t.Error("the new file is still there")
	}
	os.WriteFile(file, []byte("old"), 0o644)
	restore = keepReport(game)
	os.WriteFile(file, []byte("new"), 0o644)
	restore()
	if text, _ := os.ReadFile(file); string(text) != "old" {
		t.Errorf("the file says %q", text)
	}
}
