package main

import (
	"bufio"
	"errors"
	"flag"
	"fmt"
	"io"
	"os"
	"regexp"
	"strconv"
	"strings"
	"time"
)

// watchOptions are the launch options for watching: none about the display. Another window can only be seen above the game in Fullscreen
// Windowed, for that CS2 has no option, and a size on the command line opens a plain window. So the caller writes the mode and the
// size into the settings that it gives to CS2.
var watchOptions []string

// watch starts CS2 with a demo and leaves it open. What to do comes in as lines, and what happens goes out as lines, so that a
// window beside the game can be the remote control. Without anybody at the other end, the game is closed.
func watch(p playback, in io.Reader, out io.Writer) error {
	if p.to <= p.from {
		return errors.New("--demo, --from and --to are needed, and the part has to end after it begins")
	}
	g, err := launch(&p, watchOptions)
	if err != nil {
		return err
	}
	defer g.putBack()
	fmt.Fprintln(out, "started")
	err = control(p, g.port, g.gone, in, out)
	if err == nil {
		select {
		case <-g.gone:
			return nil
		case <-time.After(20 * time.Second):
		}
	}
	g.process.Kill()
	<-g.gone
	return err
}

var arrived = regexp.MustCompile(`^Demo Skipping finished at tick (\d+)`)

// control passes on the commands until the game is closed. Only the ones that are known here get through.
func control(p playback, port int, gone <-chan struct{}, in io.Reader, out io.Writer) error {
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
	next := c.mark()
	// the controls of CS2 itself are hidden, because it does not say when somebody uses them
	for _, command := range []string{"fps_max -1", "demo_ui_mode 0", "demo_pause_at_end 1", "demo_quitafterplayback 0", fmt.Sprintf("playdemo \"%s\" start=%d end=%d", p.demo, begin+lead, p.to)} {
		if err := c.send(command); err != nil {
			return fmt.Errorf("CS2 closed before the demo began: %w", err)
		}
	}
	at := func(l string) int {
		if m := arrived.FindStringSubmatch(l); m != nil {
			n, _ := strconv.Atoi(m[1])
			return n
		}
		return 0
	}
	arrive := func(tick int) (int, error) {
		line, ok := c.wait(next, func(l string) bool { n := at(l); return n > 0 && n >= tick-lead && n <= tick+lead }, limit)
		if !ok {
			return 0, fmt.Errorf("CS2 did not get to tick %d of the demo: %s", tick, c.last(3))
		}
		next = c.mark()
		return at(line), nil
	}
	there, err := arrive(begin)
	if err != nil {
		return err
	}
	if p.start > begin { // a jump and not another start of the demo, so that everything before it stays in reach
		c.send(fmt.Sprintf("demo_gototick %d", min(p.start, p.to-1)))
		if there, err = arrive(min(p.start, p.to-1)); err != nil {
			return err
		}
		c.send("demo_resume") // a jump can stop the demo
	}
	view := func() {
		if p.player >= 0 {
			c.send("spec_mode 1")
			c.send(fmt.Sprintf("spec_player %d", p.player+1))
		}
	}
	view()
	fmt.Fprintf(out, "at %d\n", there)

	told := make(chan string)
	done := make(chan struct{})
	defer close(done)
	go func() {
		defer close(told)
		for lines := bufio.NewScanner(in); lines.Scan(); {
			select {
			case told <- strings.TrimSpace(lines.Text()):
			case <-done:
				return
			}
		}
	}()
	paused := false
	hold := func() {
		if paused {
			c.send("demo_pause")
		} else {
			c.send("demo_resume")
		}
	}
	look := time.NewTicker(50 * time.Millisecond)
	defer look.Stop()
	for {
		select {
		case <-gone:
			return nil
		case <-c.ended:
			return nil // the game closes its console first
		case <-look.C:
			for _, l := range c.since(&next) {
				if n := at(l); n > 0 {
					hold() // a jump can start or stop the demo
					view()
					fmt.Fprintf(out, "at %d\n", n)
				}
			}
		case command, open := <-told:
			if !open {
				c.send("quit")
				return nil
			}
			word, value, _ := strings.Cut(command, " ")
			number, bad := strconv.ParseFloat(value, 64)
			switch {
			case word == "pause" || word == "resume":
				paused = word == "pause"
				hold()
			case word == "view":
				view()
			case word == "goto" && bad == nil:
				c.send(fmt.Sprintf("demo_gototick %d", min(max(1, int(number)), p.to-1)))
			case word == "speed" && bad == nil && number > 0 && number <= 16:
				c.send("demo_timescale " + strconv.FormatFloat(number, 'f', -1, 64))
			case word == "quit":
				c.send("quit")
				return nil
			}
		}
	}
}

func watchCommand(args []string) error {
	p := playback{}
	flags := flag.NewFlagSet("watch", flag.ExitOnError)
	flags.Usage = func() { fmt.Fprint(os.Stderr, help) }
	flags.StringVar(&p.demo, "demo", "", "")
	flags.StringVar(&p.game, "game", "", "")
	flags.StringVar(&p.settings, "settings", "", "")
	flags.IntVar(&p.from, "from", 1, "")
	flags.IntVar(&p.to, "to", 0, "")
	flags.IntVar(&p.start, "start", 0, "")
	flags.IntVar(&p.player, "player", -1, "")
	flags.IntVar(&p.loadIn, "load", 120, "")
	flags.Parse(args)
	if err := watch(p, os.Stdin, os.Stdout); err != nil {
		return err
	}
	fmt.Println("Counter-Strike closed")
	return nil
}
