package main

import (
	"bytes"
	"fmt"
	"io"
	"regexp"
	"strconv"
	"strings"
	"sync"
	"testing"
	"time"
)

func TestAPartIsReadFromItsText(t *testing.T) {
	for text, want := range map[string]part{"10:20": {10, 20, 0, -1}, "10:20:15": {10, 20, 15, -1}, "10:20:15:0": {10, 20, 15, 0}, "-5:20": {1, 20, 0, -1}} {
		if got, err := parsePart(text); err != nil || got != want {
			t.Errorf("%s is %v, %v", text, got, err)
		}
	}
	for _, text := range []string{"", "10", "10:10", "20:10", "10:20:a", "1:2:3:4:5"} {
		if _, err := parsePart(text); err == nil {
			t.Errorf("%q was read", text)
		}
	}
}

func TestTheCounterIsInMilliseconds(t *testing.T) {
	before := counter()
	time.Sleep(200 * time.Millisecond)
	if ms := counter() - before; ms < 150 || ms > 1500 {
		t.Errorf("0.2 s are %v ms", ms)
	}
}

// said collects what is written, while the test looks at it.
type said struct {
	mutex sync.Mutex
	text  bytes.Buffer
}

func (s *said) Write(b []byte) (int, error) {
	s.mutex.Lock()
	defer s.mutex.Unlock()
	return s.text.Write(b)
}
func (s *said) String() string { s.mutex.Lock(); defer s.mutex.Unlock(); return s.text.String() }

// obey plays the game: it answers each jump, and first with a tick on the way there. It gives everything that it was told.
func (g *gameConsole) obey(jump func(tick int) []int) []string {
	g.accept()
	g.print("ChangeGameUIState: CSGO_GAME_UI_STATE_LOADINGSCREEN -> CSGO_GAME_UI_STATE_MAINMENU\n")
	var all []string
	target := regexp.MustCompile(`^(?:demo_gototick |playdemo .* start=)(\d+)`)
	for {
		command := g.command()
		if command == "" {
			return all
		}
		all = append(all, command)
		if command == "quit" {
			g.conn.Close()
			return all
		}
		if m := target.FindStringSubmatch(command); m != nil {
			tick, _ := strconv.Atoi(m[1])
			for _, at := range jump(tick) {
				g.print(fmt.Sprintf("Demo Skipping finished at tick %d\n", at))
			}
		}
	}
}

func lead100(tick int) []int { // the first jump asks for 100 ticks more
	if tick == 1100 {
		return []int{3, 1000}
	}
	return []int{tick - 700, tick + 1}
}

func TestSeveralPartsArePlayedInOneGame(t *testing.T) {
	g := listen(t)
	told := make(chan []string, 1)
	go func() { told <- g.obey(lead100) }()
	out := &said{}
	d := director{playback: playback{demo: "a.dem", rate: 640, loadIn: 10}, list: parts{{1000, 1200, 1100, 8}, {500, 628, 0, -1}}, jumpIn: 5, out: out}
	before := counter()
	if err := d.direct(g.port(), make(chan struct{}), strings.NewReader("")); err != nil {
		t.Fatal(err)
	}
	want := []string{"fps_max -1", "demo_ui_mode 0", "demo_pause_at_end 1", "demo_quitafterplayback 0", `playdemo "a.dem" start=1100 end=1200`, "demo_pause", "spec_mode 1", "spec_player 9", "demo_resume", "spec_mode 1", "spec_player 9", "spec_mode 1", "spec_player 9", "demo_pause", "demo_resume", "demo_gototick 500", "demo_pause", "demo_resume", "demo_pause", "quit"}
	if got := <-told; strings.Join(got, "\n") != strings.Join(want, "\n") {
		t.Errorf("the game was told %q", got)
	}
	lines := strings.Split(strings.TrimSpace(out.String()), "\n")
	if len(lines) != 4 {
		t.Fatalf("it said %q", lines)
	}
	var clocks []float64
	for i, begins := range []string{"part 1 tick 1000 clock ", "part 1 end tick 1200 clock ", "part 2 tick 501 clock ", "part 2 end tick 628 clock "} {
		clock, err := strconv.ParseFloat(strings.TrimPrefix(lines[i], begins), 64)
		if err != nil {
			t.Errorf("line %d is %q", i, lines[i])
		}
		clocks = append(clocks, clock)
	}
	if first, second := clocks[1]-clocks[0], clocks[3]-clocks[2]; clocks[0] < before || first < 312 || first > 412 || second < 198 || second > 298 { // 200 and 127 ticks
		t.Errorf("the parts took %v and %v ms", first, second)
	}
}

// Somebody else decides what is played, and starts the recorder while the game waits.
func TestEachPartCanBeSaidWhileTheGameRuns(t *testing.T) {
	g := listen(t)
	told := make(chan []string, 1)
	go func() { told <- g.obey(lead100) }()
	out := &said{}
	in, say := io.Pipe()
	ended := make(chan error, 1)
	d := director{playback: playback{demo: "a.dem", rate: 640, loadIn: 10, to: 9000}, jumpIn: 5, out: out}
	go func() { ended <- d.direct(g.port(), make(chan struct{}), in) }()
	await := func(text string) {
		for i := 0; !strings.Contains(out.String(), text); i++ {
			if i > 1000 {
				t.Fatalf("%q was not said, only %q", text, out.String())
			}
			time.Sleep(5 * time.Millisecond)
		}
	}
	fmt.Fprintln(say, "part 1000:1064:0:8")
	await("part 1 ready tick 1000")
	time.Sleep(100 * time.Millisecond)
	if strings.Contains(out.String(), "clock") {
		t.Error("it began before it was told to")
	}
	fmt.Fprintln(say, "go")
	await("part 1 end tick 1064 clock ")
	fmt.Fprintln(say, "part 3000:9000:0:8")
	await("part 2 ready tick 3001")
	fmt.Fprintln(say, "go")
	await("part 2 tick 3001 clock ")
	fmt.Fprintln(say, "skip")
	fmt.Fprintln(say, "skip") // once too often
	fmt.Fprintln(say, "part 4000:9000:0:8")
	await("part 3 ready tick 4001")
	fmt.Fprintln(say, "skip") // before it began
	fmt.Fprintln(say, "part 5000:9000:0:8")
	await("part 4 ready tick 5001")
	fmt.Fprintln(say, "go")
	await("part 4 tick 5001 clock ")
	fmt.Fprintln(say, "quit") // also in the middle of a part
	if err := <-ended; err != nil {
		t.Error(err)
	}
	if got := <-told; got[4] != `playdemo "a.dem" start=1100 end=9000` || got[len(got)-1] != "quit" {
		t.Errorf("the game was told %q", got)
	}
	if strings.Contains(out.String(), "part 2 end") || strings.Contains(out.String(), "part 4 end") {
		t.Error("a part that was stopped has no end")
	}
}

func TestAJumpThatNeverArrivesHasALimit(t *testing.T) {
	g := listen(t)
	go g.obey(func(tick int) []int {
		if tick == 1100 {
			return []int{1000}
		}
		return []int{tick - 200}
	})
	d := director{playback: playback{demo: "a.dem", rate: 6400, loadIn: 10}, list: parts{{1000, 1064, 0, -1}, {5000, 5064, 0, -1}}, jumpIn: 1, out: io.Discard}
	began := time.Now()
	err := d.direct(g.port(), make(chan struct{}), nil)
	if err == nil || err.Error() != "CS2 did not get to tick 5000 of the demo within 1 s: Demo Skipping finished at tick 1000 | Demo Skipping finished at tick 4800" && !strings.HasSuffix(err.Error(), "Demo Skipping finished at tick 4800") {
		t.Errorf("the error is %v", err)
	}
	if took := time.Since(began); took > 8*time.Second {
		t.Errorf("it took %v", took)
	}
}

func TestAGameThatClosesInTheMiddleOfAPartIsAnError(t *testing.T) {
	g := listen(t)
	go func() {
		g.ready(1000)
		time.Sleep(200 * time.Millisecond)
		g.print("Host_Error\n")
		time.Sleep(50 * time.Millisecond)
		g.conn.Close()
	}()
	d := director{playback: playback{demo: "a.dem", rate: 64, loadIn: 10}, list: parts{{1000, 9000, 0, -1}}, jumpIn: 5, out: io.Discard}
	if err := d.direct(g.port(), make(chan struct{}), nil); err == nil || !strings.HasPrefix(err.Error(), "CS2 was closed before part 1 had ended: ") || !strings.HasSuffix(err.Error(), "Host_Error") {
		t.Errorf("the error is %v", err)
	}
}
