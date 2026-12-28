package main

import (
	"bufio"
	"io"
	"path/filepath"
	"slices"
	"strings"
	"testing"
)

func TestADemoIsWatchedWithARemoteControl(t *testing.T) {
	g, gone := listen(t), make(chan struct{})
	in, tell := io.Pipe()
	hear, out := io.Pipe()
	ended := make(chan error, 1)
	p := playback{demo: `C:\Demos\my demo.dem`, from: 1000, to: 9000, player: 8, loadIn: 10}
	go func() { ended <- control(p, g.port(), gone, in, out); out.Close() }()
	start := strings.Join(g.ready(1010), "\n")
	if start != "fps_max -1\ndemo_ui_mode 0\ndemo_pause_at_end 1\ndemo_quitafterplayback 0\nplaydemo \"C:\\Demos\\my demo.dem\" start=1100 end=9000" {
		t.Errorf("the game was told %q", start)
	}
	said := bufio.NewScanner(hear)
	line := func(want string) {
		t.Helper()
		if !said.Scan() || said.Text() != want {
			t.Errorf("%q was said instead of %q", said.Text(), want)
		}
	}
	told := func(want ...string) {
		t.Helper()
		for _, w := range want {
			if got := g.command(); got != w {
				t.Errorf("the game was told %q instead of %q", got, w)
			}
		}
	}
	line("at 1010")
	told("spec_mode 1", "spec_player 9")
	io.WriteString(tell, "speed 0.5\npause\n")
	told("demo_timescale 0.5", "demo_pause")
	io.WriteString(tell, "goto 5000\n")
	told("demo_gototick 5000")
	g.print("Demo Skipping finished at tick 5000\n")
	told("demo_pause", "spec_mode 1", "spec_player 9") // it stays paused after a jump
	line("at 5000")
	io.WriteString(tell, "goto 99999\nspeed 0\nspeed x\ngoto 1;quit\nexec evil\nresume\n") // too far is the end, and what is not known does not get through
	told("demo_gototick 8999", "demo_resume")
	tell.Close()
	told("quit") // nobody is there any more
	if err := <-ended; err != nil {
		t.Error(err)
	}
}

func TestAWatchedGameMayBeClosedAtAnyTime(t *testing.T) {
	g, gone := listen(t), make(chan struct{})
	in, tell := io.Pipe()
	defer tell.Close()
	go func() { g.ready(1000); g.conn.Close(); close(gone) }()
	if err := control(playback{demo: "a.dem", from: 1000, to: 9000, player: -1, loadIn: 10}, g.port(), gone, in, io.Discard); err != nil {
		t.Error(err)
	}
}

// CS2 has no launch option for Fullscreen Windowed, and a size on the command line opens a plain window. So the settings alone say how it opens.
func TestAWatchedGameGetsItsDisplayFromTheSettings(t *testing.T) {
	t.Setenv("USRLOCALCSGO", `C:\Somewhere else`)
	p := playback{demo: "a.dem", game: `C:\CS2\cs2.exe`, settings: `C:\State\demo-cs2`, to: 9}
	cs2 := command(&p, 27000, watchOptions)
	if got := strings.Join(cs2.Args[1:], " "); got != "-insecure -novid -vconport 27000" {
		t.Errorf("CS2 is started with %q", got)
	}
	last := ""
	for _, e := range cs2.Env {
		if name, value, _ := strings.Cut(e, "="); strings.EqualFold(name, "USRLOCALCSGO") {
			last = value // the last one counts
		}
	}
	if last != p.settings || cs2.Dir != filepath.Dir(p.game) {
		t.Errorf("CS2 would read its settings in %q and run in %q", last, cs2.Dir)
	}
	for _, o := range []string{"-windowed", "-sw", "-noborder", "-fullscreen", "-width", "-w", "-height", "-h"} {
		if slices.Contains(cs2.Args, o) {
			t.Errorf("%s is on the command line", o)
		}
	}
}

func TestWatchingBeginsInTheMiddle(t *testing.T) {
	g, gone := listen(t), make(chan struct{})
	in, tell := io.Pipe()
	hear, out := io.Pipe()
	ended := make(chan error, 1)
	go func() {
		ended <- control(playback{demo: "a.dem", from: 1, start: 5000, to: 9000, player: 8, loadIn: 10}, g.port(), gone, in, out)
		out.Close()
	}()
	if start := g.ready(101); start[len(start)-1] != `playdemo "a.dem" start=101 end=9000` { // the whole demo stays in reach
		t.Errorf("the game was told %q", start)
	}
	if got := g.command(); got != "demo_gototick 5000" {
		t.Errorf("the game was told %q", got)
	}
	g.print("Demo Skipping finished at tick 5001\n")
	said := bufio.NewScanner(hear)
	if !said.Scan() || said.Text() != "at 5001" {
		t.Errorf("%q was said", said.Text())
	}
	for _, want := range []string{"demo_resume", "spec_mode 1", "spec_player 9"} {
		if got := g.command(); got != want {
			t.Errorf("the game was told %q instead of %q", got, want)
		}
	}
	tell.Close()
	g.command()
	if err := <-ended; err != nil {
		t.Error(err)
	}
}
