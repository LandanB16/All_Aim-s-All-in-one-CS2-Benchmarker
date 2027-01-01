package main

import (
	"errors"
	"flag"
	"fmt"
	"net"
	"os"
	"os/exec"
	"os/signal"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"
	"time"

	"golang.org/x/sys/windows/registry"
)

// CS2 begins a range of a demo so many ticks before its start.
const lead = 100

const report = "timedemo_profile.csv" // CS2 writes it into its own folder at the end of a range

type ticks []int

func (t *ticks) String() string { return fmt.Sprint(*t) }
func (t *ticks) Set(s string) error {
	n, err := strconv.Atoi(s)
	if err == nil {
		*t = append(*t, n)
	}
	return err
}

type playback struct {
	demo, game, settings  string
	from, to, player      int
	width, height, loadIn int
	rate                  float64
	views                 ticks
}

// findGame looks where Steam has installed CS2.
func findGame() (string, error) {
	k, err := registry.OpenKey(registry.CURRENT_USER, `Software\Valve\Steam`, registry.QUERY_VALUE)
	if err != nil {
		return "", errors.New("Steam was not found. Say where cs2.exe is with --game")
	}
	defer k.Close()
	steam, _, _ := k.GetStringValue("SteamPath")
	libraries := []string{steam}
	if text, err := os.ReadFile(filepath.Join(steam, "steamapps", "libraryfolders.vdf")); err == nil {
		for _, m := range regexp.MustCompile(`"path"\s+"([^"]+)"`).FindAllStringSubmatch(string(text), -1) {
			libraries = append(libraries, strings.ReplaceAll(m[1], `\\`, `\`))
		}
	}
	for _, l := range libraries {
		exe := filepath.Join(l, "steamapps", "common", "Counter-Strike Global Offensive", "game", "bin", "win64", "cs2.exe")
		if _, err := os.Stat(exe); err == nil {
			return exe, nil
		}
	}
	return "", errors.New("CS2 was not found. Say where cs2.exe is with --game")
}

func freePort() (int, error) {
	l, err := net.Listen("tcp", "127.0.0.1:0")
	if err != nil {
		return 0, err
	}
	defer l.Close()
	return l.Addr().(*net.TCPAddr).Port, nil
}

// keepReport remembers the report that is there now, and returns what puts it back.
func keepReport(game string) func() {
	file := filepath.Join(filepath.Dir(game), "..", "..", "csgo", report)
	before, err := os.ReadFile(file)
	return func() {
		if err == nil {
			os.WriteFile(file, before, 0o644)
		} else if errors.Is(err, os.ErrNotExist) {
			os.Remove(file)
		}
	}
}

// game is a CS2 that was started here.
type game struct {
	process *os.Process
	port    int
	gone    chan struct{}
	putBack func()
}

// launch looks at what it is told, and starts CS2 without VAC and with its remote console.
func launch(p *playback, more []string) (*game, error) {
	if p.demo == "" {
		return nil, errors.New("--demo is needed")
	}
	if strings.ContainsAny(p.demo, "\";") {
		return nil, errors.New("CS2 cannot play a demo with such a name")
	}
	if _, err := os.Stat(p.demo); err != nil {
		return nil, err
	}
	if p.game == "" {
		found, err := findGame()
		if err != nil {
			return nil, err
		}
		p.game = found
	}
	port, err := freePort()
	if err != nil {
		return nil, err
	}
	putBack := keepReport(p.game)
	cs2 := exec.Command(p.game, append([]string{"-insecure", "-novid", "-vconport", strconv.Itoa(port)}, more...)...)
	cs2.Dir, cs2.Env = filepath.Dir(p.game), os.Environ()
	if p.settings != "" {
		cs2.Env = append(cs2.Env, "USRLOCALCSGO="+p.settings) // CS2 reads and writes its settings there, and not those of the user
	}
	if err := cs2.Start(); err != nil {
		return nil, fmt.Errorf("CS2 could not be started: %w", err)
	}
	gone := make(chan struct{})
	go func() { cs2.Wait(); close(gone) }()
	stop := make(chan os.Signal, 1)
	signal.Notify(stop, os.Interrupt)
	go func() { <-stop; cs2.Process.Kill() }()
	return &game{cs2.Process, port, gone, putBack}, nil
}

// play starts CS2, plays a part of a demo from the view of a player and waits until the game has closed itself. Nothing is
// installed into the game: the start and the end are its own options, and the rest goes through its own remote console.
func play(p playback) error {
	if p.demo == "" || p.to <= p.from {
		return errors.New("--demo, --from and --to are needed, and the part has to end after it begins")
	}
	args := []string{}
	if p.width > 0 && p.height > 0 {
		args = append(args, "-fullscreen", "-width", strconv.Itoa(p.width), "-height", strconv.Itoa(p.height))
	}
	g, err := launch(&p, args)
	if err != nil {
		return err
	}
	defer g.putBack()
	err = direct(p, g.port, g.gone)
	if err != nil {
		g.process.Kill()
	}
	<-g.gone
	return err
}

var limitAnswer = regexp.MustCompile(`(^|\W)"?fps_max"?\s*=`)

// fpsLimit is what the game answered when it was asked for its limit of the FPS, or nothing. The answer came long before the
// demo began to play, so it is not waited for.
func fpsLimit(c *console, from int) string {
	line, _ := c.wait(from, limitAnswer.MatchString, 0)
	return line
}

// direct tells the running game what to do.
func direct(p playback, port int, gone <-chan struct{}) error {
	limit := time.Duration(p.loadIn) * time.Second
	c, err := connect(port, gone, limit)
	if err != nil {
		return err
	}
	defer c.conn.Close()
	if _, ok := c.wait(0, func(l string) bool { return strings.Contains(l, "CSGO_GAME_UI_STATE_MAINMENU") }, limit); !ok {
		return fmt.Errorf("CS2 did not reach its main menu: %s", c.last(3))
	}
	begin := max(1, p.from)
	from := c.mark()
	for _, command := range []string{"fps_max -1", "fps_max", "demo_ui_mode 0", "demo_pause_at_end 0", "demo_quitafterplayback 1", fmt.Sprintf("playdemo \"%s\" start=%d end=%d", p.demo, begin+lead, p.to)} {
		if err := c.send(command); err != nil {
			return fmt.Errorf("CS2 closed before the demo began: %w", err)
		}
	}
	there := regexp.MustCompile(`^Demo Skipping finished at tick (\d+)`)
	at := 0
	_, ok := c.wait(from, func(l string) bool {
		if m := there.FindStringSubmatch(l); m != nil {
			at, _ = strconv.Atoi(m[1])
			return at >= begin-lead && at <= begin+lead && at > 0
		}
		return false
	}, limit)
	if !ok {
		return fmt.Errorf("CS2 did not get to tick %d of the demo: %s", begin, c.last(3))
	}
	reached := time.Now()
	fmt.Printf("The demo plays from tick %d\n", at)
	if limit := fpsLimit(c, from); limit != "" {
		fmt.Printf("CS2 answered: %s\n", limit) // the app reads from it whether the game took the limit as it was told
	}
	view := func() {
		if p.player >= 0 {
			c.send("spec_mode 1")                             // first the view through the eyes, or the next command can be ignored
			c.send(fmt.Sprintf("spec_player %d", p.player+1)) // the game counts from 1
		}
	}
	view()
	for _, tick := range p.views {
		time.AfterFunc(time.Until(reached.Add(time.Duration(float64(tick-at)/p.rate*float64(time.Second)))), view)
	}
	left := time.Duration(float64(p.to-at)/p.rate*float64(time.Second)) + 60*time.Second
	whole := false // CS2 also says that the playback is finished when it was ended before its time, and then another part would be measured
	_, ok = c.wait(from, func(l string) bool {
		whole = whole || strings.Contains(l, "demo reached end tick")
		return strings.HasPrefix(l, "Demo playback finished")
	}, left)
	if !ok || !whole {
		return fmt.Errorf("CS2 did not play the part to its end: %s", c.last(3))
	}
	select {
	case <-gone:
		return nil
	case <-time.After(30 * time.Second):
		return errors.New("CS2 played the part, but did not close itself")
	}
}

func playCommand(args []string) error {
	p := playback{}
	flags := flag.NewFlagSet("play", flag.ExitOnError)
	flags.Usage = func() { fmt.Fprint(os.Stderr, help) }
	flags.StringVar(&p.demo, "demo", "", "")
	flags.StringVar(&p.game, "game", "", "")
	flags.StringVar(&p.settings, "settings", "", "")
	flags.IntVar(&p.from, "from", 1, "")
	flags.IntVar(&p.to, "to", 0, "")
	flags.IntVar(&p.player, "player", -1, "")
	flags.IntVar(&p.width, "width", 0, "")
	flags.IntVar(&p.height, "height", 0, "")
	flags.IntVar(&p.loadIn, "load", 120, "")
	flags.Float64Var(&p.rate, "rate", 64, "")
	flags.Var(&p.views, "view", "")
	flags.Parse(args)
	if p.rate <= 0 {
		return errors.New("--rate must be more than 0")
	}
	if err := play(p); err != nil {
		return err
	}
	fmt.Println("Counter-Strike closed")
	return nil
}
