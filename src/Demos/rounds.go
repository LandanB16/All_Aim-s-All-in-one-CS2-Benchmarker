package main

import (
	"bufio"
	"errors"
	"flag"
	"fmt"
	"io"
	"os"
	"strconv"
	"strings"
	"time"
	"unsafe"

	"golang.org/x/sys/windows"
)

// near is how many ticks a jump may end beside its target. While CS2 jumps it can name other ticks, and those are not the arrival.
const near = 16

// part is a piece of the demo that is measured. At the tick view the player is looked for again, for example when the players can move.
type part struct{ from, to, view, player int }

func parsePart(s string) (part, error) {
	p := part{player: -1}
	fields := strings.Split(s, ":")
	if len(fields) < 2 || len(fields) > 4 {
		return p, fmt.Errorf("%q is no part. It has to be from:to:view:player", s)
	}
	for i, at := range []*int{&p.from, &p.to, &p.view, &p.player}[:len(fields)] {
		n, err := strconv.Atoi(fields[i])
		if err != nil {
			return p, fmt.Errorf("%q is no part: %w", s, err)
		}
		*at = n
	}
	p.from = max(1, p.from)
	if p.to <= p.from {
		return p, fmt.Errorf("the part %q ends before it begins", s)
	}
	return p, nil
}

type parts []part

func (l *parts) String() string { return fmt.Sprint(*l) }
func (l *parts) Set(s string) error {
	p, err := parsePart(s)
	if err == nil {
		*l = append(*l, p)
	}
	return err
}

var queryCounter, queryFrequency = windows.NewLazySystemDLL("kernel32.dll").NewProc("QueryPerformanceCounter"), windows.NewLazySystemDLL("kernel32.dll").NewProc("QueryPerformanceFrequency")

// counter is the counter of Windows in milliseconds. The recorder writes the time of each frame on the same one.
func counter() float64 {
	var now, frequency int64
	queryCounter.Call(uintptr(unsafe.Pointer(&now)))
	queryFrequency.Call(uintptr(unsafe.Pointer(&frequency)))
	return float64(now) / float64(frequency) * 1000
}

// director leads one CS2 through several parts of a demo.
type director struct {
	playback
	list   parts // empty when somebody says each part while the game runs
	jumpIn int   // so many seconds a jump may take
	out    io.Writer

	c    *console
	gone <-chan struct{}
	told chan string
	next int // the first line of the console that was not looked at yet
}

var (
	errLeft = errors.New("nobody wants more") // the other end was closed or said quit
	errSkip = errors.New("not this one")
)

// rounds starts CS2 once and plays several parts of a demo. It says when each of them began and ended, on the clock of the recorder.
func rounds(d director, in io.Reader) error {
	args := []string{}
	if d.width > 0 && d.height > 0 {
		args = append(args, "-fullscreen", "-width", strconv.Itoa(d.width), "-height", strconv.Itoa(d.height))
	}
	g, err := launch(&d.playback, args)
	if err != nil {
		return err
	}
	defer g.putBack()
	fmt.Fprintln(d.out, "started")
	err = d.direct(g.port, g.gone, in)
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

func (d *director) direct(port int, gone <-chan struct{}, in io.Reader) error {
	limit := time.Duration(d.loadIn) * time.Second
	c, err := connect(port, gone, limit)
	if err != nil {
		return err
	}
	defer c.conn.Close()
	d.c, d.gone = c, gone
	if len(d.list) == 0 {
		done := make(chan struct{})
		defer close(done)
		d.told = make(chan string)
		go func() {
			defer close(d.told)
			for lines := bufio.NewScanner(in); lines.Scan(); {
				select {
				case d.told <- strings.TrimSpace(lines.Text()):
				case <-done:
					return
				}
			}
		}()
	}
	err = d.all(limit)
	if err == nil || errors.Is(err, errLeft) {
		c.send("quit")
		return nil
	}
	return err
}

func (d *director) all(limit time.Duration) error {
	if _, err := d.see("reach its main menu", limit, func(l string) bool { return strings.Contains(l, "CSGO_GAME_UI_STATE_MAINMENU") }); err != nil {
		return err
	}
	for i := 1; ; i++ {
		p, more, err := d.wanted(i)
		if err != nil || !more {
			return err
		}
		at := 0
		if i == 1 { // the demo is opened at the first part
			end := d.to
			for _, other := range d.list {
				end = max(end, other.to)
			}
			// after the last part the demo waits, and the controls of CS2 are hidden
			for _, command := range []string{"fps_max -1", "demo_ui_mode 0", "demo_pause_at_end 1", "demo_quitafterplayback 0", fmt.Sprintf("playdemo \"%s\" start=%d end=%d", d.demo, p.from+lead, max(end, p.to))} {
				if err := d.c.send(command); err != nil {
					return fmt.Errorf("CS2 closed before the demo began: %w", err)
				}
			}
			if at, err = d.arrive(p.from, lead, limit); err != nil {
				return err
			}
		}
		if at < p.from-near || at > p.from+near {
			d.c.send("demo_resume") // an older CS2 only jumps when the demo is not paused
			if err := d.c.send(fmt.Sprintf("demo_gototick %d", p.from)); err != nil {
				return fmt.Errorf("CS2 closed: %w", err)
			}
			if at, err = d.arrive(p.from, near, time.Duration(d.jumpIn)*time.Second); err != nil {
				return err
			}
		}
		if err := d.play(i, p, at); err != nil {
			return err
		}
	}
}

// wanted is the next part: from the list, or what the other end says.
func (d *director) wanted(i int) (part, bool, error) {
	if len(d.list) > 0 {
		if i > len(d.list) {
			return part{}, false, nil
		}
		return d.list[i-1], true, nil
	}
	text, err := d.hear("part ")
	for errors.Is(err, errSkip) { // the part had ended already
		text, err = d.hear("part ")
	}
	if err != nil {
		return part{}, false, err
	}
	p, err := parsePart(text)
	return p, err == nil, err
}

// play waits until it may begin and plays the part to its end.
func (d *director) play(i int, p part, at int) error {
	d.c.send("demo_pause") // nothing is lost while the recorder starts
	view := func() {
		if p.player >= 0 {
			d.c.send("spec_mode 1")
			d.c.send(fmt.Sprintf("spec_player %d", p.player+1))
		}
	}
	view()
	if len(d.list) == 0 {
		fmt.Fprintf(d.out, "part %d ready tick %d\n", i, at)
		if _, err := d.hear("go"); errors.Is(err, errSkip) {
			return nil
		} else if err != nil {
			return err
		}
	}
	began, clock := time.Now(), counter()
	if err := d.c.send("demo_resume"); err != nil {
		return fmt.Errorf("CS2 closed: %w", err)
	}
	fmt.Fprintf(d.out, "part %d tick %d clock %.4f\n", i, at, clock)
	view() // CS2 can ignore it on the tick of a jump
	after := func(tick int) time.Duration {
		return time.Until(began.Add(time.Duration(float64(tick-at) / d.rate * float64(time.Second))))
	}
	if p.view > at {
		timer := time.AfterFunc(after(p.view), view)
		defer timer.Stop()
	}
	end := time.After(after(p.to))
	for {
		select {
		case <-end:
			fmt.Fprintf(d.out, "part %d end tick %d clock %.4f\n", i, p.to, counter())
			d.c.send("demo_pause")
			return nil
		case <-d.gone:
			return fmt.Errorf("CS2 was closed before part %d had ended: %s", i, d.c.last(3))
		case <-d.c.ended:
			return fmt.Errorf("CS2 was closed before part %d had ended: %s", i, d.c.last(3))
		case line, open := <-d.told:
			if !open || line == "quit" {
				return errLeft
			}
			if line == "skip" { // something was in the way, and the next part can come at once
				d.c.send("demo_pause")
				return nil
			}
		}
	}
}

// hear waits for a line of the other end and gives what comes after its first word.
func (d *director) hear(word string) (string, error) {
	for {
		select {
		case line, open := <-d.told:
			if !open || line == "quit" {
				return "", errLeft
			}
			if line == "skip" {
				return "", errSkip
			}
			if rest, ok := strings.CutPrefix(line, word); ok {
				return rest, nil
			}
		case <-d.gone:
			return "", fmt.Errorf("CS2 was closed: %s", d.c.last(3))
		case <-d.c.ended:
			return "", fmt.Errorf("CS2 was closed: %s", d.c.last(3))
		}
	}
}

// arrive waits until CS2 says that a jump has ended near this tick, and gives the tick at which it did.
func (d *director) arrive(tick, by int, limit time.Duration) (int, error) {
	at := 0
	_, err := d.see(fmt.Sprintf("get to tick %d of the demo", tick), limit, func(l string) bool {
		m := arrived.FindStringSubmatch(l)
		if m == nil {
			return false
		}
		at, _ = strconv.Atoi(m[1])
		return at > 0 && at >= tick-by && at <= tick+by
	})
	return at, err
}

// see waits for a line of the console, but no longer than somebody listens.
func (d *director) see(what string, limit time.Duration, right func(string) bool) (string, error) {
	timeout := time.After(limit)
	look := time.NewTicker(5 * time.Millisecond)
	defer look.Stop()
	find := func() (string, bool) {
		for _, l := range d.c.since(&d.next) {
			if right(l) {
				return l, true
			}
		}
		return "", false
	}
	for {
		select {
		case <-look.C:
			if l, ok := find(); ok {
				return l, nil
			}
		case <-timeout:
			return "", fmt.Errorf("CS2 did not %s within %.0f s: %s", what, limit.Seconds(), d.c.last(3))
		case <-d.c.ended:
			if l, ok := find(); ok {
				return l, nil
			}
			return "", fmt.Errorf("CS2 closed and did not %s: %s", what, d.c.last(3))
		}
	}
}

func roundsCommand(args []string) error {
	d := director{out: os.Stdout}
	flags := flag.NewFlagSet("rounds", flag.ExitOnError)
	flags.Usage = func() { fmt.Fprint(os.Stderr, help) }
	flags.StringVar(&d.demo, "demo", "", "")
	flags.StringVar(&d.game, "game", "", "")
	flags.StringVar(&d.settings, "settings", "", "")
	flags.IntVar(&d.to, "to", 0, "")
	flags.IntVar(&d.width, "width", 0, "")
	flags.IntVar(&d.height, "height", 0, "")
	flags.IntVar(&d.loadIn, "load", 120, "")
	flags.IntVar(&d.jumpIn, "jump", 60, "")
	flags.Float64Var(&d.rate, "rate", 64, "")
	flags.Var(&d.list, "part", "")
	flags.Parse(args)
	if d.rate <= 0 {
		return errors.New("--rate must be more than 0")
	}
	if len(d.list) == 0 && d.to <= 0 {
		return errors.New("--part is needed, or --to when the parts are said later")
	}
	if err := rounds(d, os.Stdin); err != nil {
		return err
	}
	fmt.Println("Counter-Strike closed")
	return nil
}
