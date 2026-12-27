package main

import (
	"bufio"
	"io"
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
