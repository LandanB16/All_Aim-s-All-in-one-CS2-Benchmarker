package main

import (
	"bytes"
	"encoding/binary"
	"fmt"
	"io"
	"net"
	"strings"
	"testing"
	"time"
)

// gameConsole is the side of CS2: it listens on a port of this PC, as the game does.
type gameConsole struct {
	*testing.T
	listener net.Listener
	conn     net.Conn
}

func listen(t *testing.T) *gameConsole {
	l, err := net.Listen("tcp", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { l.Close() })
	return &gameConsole{T: t, listener: l}
}

func (g *gameConsole) port() int { return g.listener.Addr().(*net.TCPAddr).Port }

func (g *gameConsole) accept() {
	conn, err := g.listener.Accept()
	if err != nil {
		g.Error(err)
		return
	}
	g.conn = conn
	conn.SetDeadline(time.Now().Add(20 * time.Second))
}

// packet has the head that the game sends: a name, a version, the length of everything, and a number.
func packet(name string, body []byte) []byte {
	p := append([]byte(name), 0, 0xD4, 0, 0, 0, 0, 0, 0)
	p = append(p, body...)
	binary.BigEndian.PutUint16(p[8:], uint16(len(p)))
	return p
}

// printed is what the game sends for text in its console. The text comes after 28 bytes about its channel and color.
func printed(text string) []byte {
	return packet("PRNT", append(make([]byte, printHead), text+"\x00"...))
}

func (g *gameConsole) print(text string) { g.conn.Write(printed(text)) }

// command reads the next command and checks everything around it.
func (g *gameConsole) command() string {
	head := make([]byte, 12)
	if _, err := io.ReadFull(g.conn, head); err != nil {
		return ""
	}
	if !bytes.Equal(head[:8], []byte{'C', 'M', 'N', 'D', 0, 0xD4, 0, 0}) || head[10] != 0 || head[11] != 0 {
		g.Errorf("the head of a command is % x", head)
	}
	body := make([]byte, int(head[8])<<8+int(head[9])-12)
	if _, err := io.ReadFull(g.conn, body); err != nil {
		g.Error(err)
		return ""
	}
	if len(body) == 0 || bytes.IndexByte(body, 0) != len(body)-1 {
		g.Errorf("the command %q does not end with its only zero", body)
		return ""
	}
	return string(body[:len(body)-1])
}

// both gives the two ends of a connection.
func both(t *testing.T) (*gameConsole, *console) {
	g := listen(t)
	c, err := connect(g.port(), nil, 5*time.Second)
	if err != nil {
		t.Fatal(err)
	}
	g.accept()
	t.Cleanup(func() { c.conn.Close(); g.conn.Close() })
	return g, c
}

func is(line string) func(string) bool { return func(l string) bool { return l == line } }

func TestALineThatArrivesInPiecesIsOneLine(t *testing.T) {
	g, c := both(t)
	all := append(append(packet("AINF", make([]byte, 77)), printed("first\n")...), printed("  Demo Skipping finished at tick 6400\r\n\nlast one \n")...)
	for _, piece := range [][]byte{all[:5], all[5:95], all[95:140], all[140:145], all[145:]} { // also in the middle of a head
		g.conn.Write(piece)
		time.Sleep(30 * time.Millisecond)
	}
	if _, ok := c.wait(0, is("last one"), 5*time.Second); !ok {
		t.Fatal("the last line did not arrive")
	}
	if got := strings.Join(c.lines, "|"); got != "first|Demo Skipping finished at tick 6400|last one" {
		t.Errorf("the lines are %q", got)
	}
	if got := c.last(2); got != "Demo Skipping finished at tick 6400 | last one" {
		t.Errorf("the last lines are %q", got)
	}
}

func TestOnlyWhatIsPrintedAfterAMarkIsFound(t *testing.T) {
	g, c := both(t)
	g.print("Demo playback finished\n")
	if line, ok := c.wait(0, func(l string) bool { return strings.HasPrefix(l, "Demo playback") }, 5*time.Second); !ok || line != "Demo playback finished" {
		t.Fatalf("the line is %q, %v", line, ok)
	}
	from := c.mark()
	if _, ok := c.wait(from, is("Demo playback finished"), 100*time.Millisecond); ok {
		t.Error("an old line was found")
	}
	g.print("Demo playback finished\n")
	if _, ok := c.wait(from, is("Demo playback finished"), 5*time.Second); !ok {
		t.Error("the new line was not found")
	}
}

func TestACommandHasTheFormatOfTheGame(t *testing.T) {
	g, c := both(t)
	for _, command := range []string{"demo_ui_mode 0", `playdemo "C:\Demos\my demo.dem" start=740 end=5000`, strings.Repeat("a", 300)} { // the length of the last one needs two bytes
		if err := c.send(command); err != nil {
			t.Fatal(err)
		}
		if got := g.command(); got != command {
			t.Errorf("%q arrived as %q", command, got)
		}
	}
}

func TestAClosedConnectionIsNoticedAtOnce(t *testing.T) {
	g, c := both(t)
	g.print("the last words\n")
	g.conn.Close()
	began := time.Now()
	if _, ok := c.wait(0, is("something else"), 20*time.Second); ok || time.Since(began) > 5*time.Second {
		t.Errorf("found: %v, after %v", ok, time.Since(began))
	}
	if _, ok := c.wait(0, is("the last words"), time.Second); !ok {
		t.Error("what was printed before is lost")
	}
	var err error
	for i := 0; i < 100 && err == nil; i++ { // Windows only knows after the first try that nobody is there any more
		err = c.send("quit")
		time.Sleep(10 * time.Millisecond)
	}
	if err == nil {
		t.Error("a command to a closed game is no error")
	}
}

func TestAPacketThatCannotBeRightEndsTheConnection(t *testing.T) {
	g, c := both(t)
	g.conn.Write([]byte{'P', 'R', 'N', 'T', 0, 0xD4, 0, 0, 0, 5, 0, 0}) // shorter than its own head
	select {
	case <-c.ended:
	case <-time.After(5 * time.Second):
		t.Error("it is still read")
	}
}

func TestAGameThatClosesOrStaysSilentWhileItStartsIsNotWaitedFor(t *testing.T) {
	g := listen(t)
	port := g.port()
	g.listener.Close()
	gone := make(chan struct{})
	close(gone)
	if _, err := connect(port, gone, 20*time.Second); err == nil || err.Error() != "CS2 closed while it was starting" {
		t.Errorf("the error is %v", err)
	}
	if _, err := connect(port, make(chan struct{}), 50*time.Millisecond); err == nil || !strings.HasPrefix(err.Error(), "the console of CS2 did not answer: ") {
		t.Errorf("the error is %v", err)
	}
}

// ready answers as the game does until the demo plays. Then the part of the test goes on.
func (g *gameConsole) ready(at int) (commands []string) {
	g.accept()
	g.print("ChangeGameUIState: CSGO_GAME_UI_STATE_LOADINGSCREEN -> CSGO_GAME_UI_STATE_MAINMENU\n")
	for len(commands) == 0 || !strings.HasPrefix(commands[len(commands)-1], "playdemo ") {
		commands = append(commands, g.command())
	}
	g.print("fps_max = -1\n")
	g.print("No such cvar\n")
	g.print("Demo Skipping finished at tick 3\n") // the jump to the first tick comes before that to the part
	g.print(fmt.Sprintf("Demo Skipping finished at tick %d\n", at))
	return commands
}

func TestAPartIsPlayedFromTheViewOfThePlayer(t *testing.T) {
	g, gone := listen(t), make(chan struct{})
	told := make(chan []string, 1)
	go func() {
		all := g.ready(1010)
		for len(all) < 10 {
			all = append(all, g.command())
		}
		g.print("CL:  disconnect demo reached end tick\n")
		g.print("Demo playback finished ( 1.0 seconds)\n")
		g.conn.Close()
		close(gone)
		told <- all
	}()
	p := playback{demo: `C:\Demos\my demo.dem`, from: 1000, to: 1500, player: 8, rate: 64, loadIn: 10, views: ticks{1015}}
	if err := direct(p, g.port(), gone); err != nil {
		t.Fatal(err)
	}
	want := []string{"fps_max -1", "fps_max", "demo_ui_mode 0", "demo_pause_at_end 0", "demo_quitafterplayback 1", `playdemo "C:\Demos\my demo.dem" start=1100 end=1500`, "spec_mode 1", "spec_player 9", "spec_mode 1", "spec_player 9"} // the game counts players from 1 and begins 100 ticks early
	if got := <-told; strings.Join(got, "\n") != strings.Join(want, "\n") {
		t.Errorf("the game was told %q", got)
	}
}

func TestAPlaybackThatFailsSaysWhy(t *testing.T) {
	p := playback{demo: "a.dem", from: 1000, to: 1100, player: -1, rate: 64, loadIn: 10}
	for _, c := range []struct {
		want string
		game func(*gameConsole)
	}{
		{"CS2 did not reach its main menu: No Steam", func(g *gameConsole) { g.accept(); g.print("No Steam\n") }},
		{"CS2 did not get to tick 1000 of the demo: No such cvar | Demo Skipping finished at tick 3 | Demo Skipping finished at tick 5000", func(g *gameConsole) { g.ready(5000) }},
		{"CS2 did not play the part to its end: Demo Skipping finished at tick 3 | Demo Skipping finished at tick 1000 | Host_Error", func(g *gameConsole) { g.ready(1000); g.print("Host_Error\n") }},
		// seen in the real game after a "quit" in the middle: it says that the playback is finished then too
		{"CS2 did not play the part to its end: Demo Skipping finished at tick 1000 | Disconnecting from server: NETWORK_DISCONNECT_EXITING | Demo playback finished ( 22.0 seconds", func(g *gameConsole) {
			g.ready(1000)
			g.print("Disconnecting from server: NETWORK_DISCONNECT_EXITING\n")
			g.print("Demo playback finished ( 22.0 seconds\n")
		}},
	} {
		g, gone := listen(t), make(chan struct{})
		go func() { c.game(g); g.conn.Close(); close(gone) }()
		if err := direct(p, g.port(), gone); err == nil || err.Error() != c.want {
			t.Errorf("the error is %v instead of %s", err, c.want)
		}
	}
}

func TestTheLimitThatTheGameAnswersIsFound(t *testing.T) {
	g, c := both(t)
	if got := fpsLimit(c, c.mark()); got != "" {
		t.Errorf("a limit was found before the game answered: %q", got)
	}
	from := c.mark()
	g.print("[Console] fps_max -1\nfps_max = 0\n") // what was sent is repeated, and is no answer
	c.wait(from, is("fps_max = 0"), time.Second)
	if got := fpsLimit(c, from); got != "fps_max = 0" {
		t.Errorf("the limit is %q", got)
	}
}
