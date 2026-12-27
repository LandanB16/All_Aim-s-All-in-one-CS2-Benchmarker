package main

import (
	"encoding/binary"
	"fmt"
	"io"
	"net"
	"strings"
	"sync"
	"time"
)

// console is the remote console that is part of CS2 (VConsole2). The game listens on a port of this PC, takes commands and
// sends everything that it prints. A packet has a head of 12 bytes: four letters, a version, the length of all of it and a
// number that is not needed here. The format is described by https://github.com/theokyr/CS2RemoteConsole (MIT).
type console struct {
	conn  net.Conn
	mutex sync.Mutex
	lines []string
	news  chan struct{}
	ended chan struct{}
}

const headSize, printHead, version = 12, 28, 0x00D40000

func connect(port int, gone <-chan struct{}, limit time.Duration) (*console, error) {
	end := time.Now().Add(limit)
	for {
		conn, err := net.DialTimeout("tcp", fmt.Sprintf("127.0.0.1:%d", port), time.Second)
		if err == nil {
			c := &console{conn: conn, news: make(chan struct{}, 1), ended: make(chan struct{})}
			go c.read()
			return c, nil
		}
		select {
		case <-gone:
			return nil, fmt.Errorf("CS2 closed while it was starting")
		case <-time.After(100 * time.Millisecond):
		}
		if time.Now().After(end) {
			return nil, fmt.Errorf("the console of CS2 did not answer: %w", err)
		}
	}
}

func (c *console) read() {
	defer close(c.ended)
	head := make([]byte, headSize)
	for {
		if _, err := io.ReadFull(c.conn, head); err != nil {
			return
		}
		size := int(binary.BigEndian.Uint16(head[8:]))
		if size < headSize {
			return
		}
		body := make([]byte, size-headSize)
		if _, err := io.ReadFull(c.conn, body); err != nil {
			return
		}
		if string(head[:4]) != "PRNT" || len(body) < printHead {
			continue
		}
		text, _, _ := strings.Cut(string(body[printHead:]), "\x00")
		c.mutex.Lock()
		for _, line := range strings.Split(text, "\n") {
			if line = strings.TrimSpace(line); line != "" {
				c.lines = append(c.lines, line)
			}
		}
		c.mutex.Unlock()
		select {
		case c.news <- struct{}{}:
		default:
		}
	}
}

func (c *console) send(command string) error {
	packet := make([]byte, headSize, headSize+len(command)+1)
	copy(packet, "CMND")
	binary.BigEndian.PutUint32(packet[4:], version)
	packet = append(append(packet, command...), 0)
	binary.BigEndian.PutUint16(packet[8:], uint16(len(packet)))
	_, err := c.conn.Write(packet)
	return err
}

// mark is the place after the last line so far. A search from there does not find what was printed before.
func (c *console) mark() int {
	c.mutex.Lock()
	defer c.mutex.Unlock()
	return len(c.lines)
}

// wait looks at each new line until one of them is the right one.
func (c *console) wait(from int, right func(string) bool, limit time.Duration) (string, bool) {
	timeout := time.After(limit)
	for {
		c.mutex.Lock()
		for ; from < len(c.lines); from++ {
			if right(c.lines[from]) {
				line := c.lines[from]
				c.mutex.Unlock()
				return line, true
			}
		}
		c.mutex.Unlock()
		select {
		case <-c.news:
		case <-c.ended:
			c.mutex.Lock()
			more := from < len(c.lines)
			c.mutex.Unlock()
			if !more {
				return "", false
			}
		case <-timeout:
			return "", false
		}
	}
}

// since gives the lines after a place and moves the place behind them.
func (c *console) since(from *int) []string {
	c.mutex.Lock()
	defer c.mutex.Unlock()
	fresh := append([]string(nil), c.lines[*from:]...)
	*from = len(c.lines)
	return fresh
}

// last gives the newest lines, for an error message.
func (c *console) last(count int) string {
	c.mutex.Lock()
	defer c.mutex.Unlock()
	return strings.Join(c.lines[max(0, len(c.lines)-count):], " | ")
}
