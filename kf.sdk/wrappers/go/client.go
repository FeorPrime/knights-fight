package kfsdk

/*
#include <stdlib.h>
#include "kf/sdk/c/kf_sdk.h"
*/
import "C"

import (
	"runtime"
	"unsafe"
)

// Client is a client of the API. It keeps the session - the name, the bearer
// token and the OTP seed - so the commands do not repeat the credentials.
type Client struct {
	handle *C.kf_sdk_client
}

// Open opens a client. It touches no network, so it never fails because the
// server is down.
func Open(config Config) (*Client, error) {
	native := config.toC()
	var err C.kf_sdk_error
	handle := C.kf_sdk_client_create(&native, &err)
	if handle == nil {
		return nil, sdkError(&err)
	}
	client := &Client{handle: handle}
	runtime.SetFinalizer(client, (*Client).Close)
	return client, nil
}

// Close releases the client. Calling it twice is safe.
func (c *Client) Close() {
	if c.handle == nil {
		return
	}
	C.kf_sdk_client_destroy(c.handle)
	c.handle = nil
}

func (c *Client) require() (*C.kf_sdk_client, error) {
	if c.handle == nil {
		return nil, &SdkError{Code: StatusProtocol, Message: "The client is closed."}
	}
	return c.handle, nil
}

// CreateChallenger registers a challenger.
func (c *Client) CreateChallenger(name, secret string) error {
	handle, err := c.require()
	if err != nil {
		return err
	}
	nameC := C.CString(name)
	defer C.free(unsafe.Pointer(nameC))
	secretC := C.CString(secret)
	defer C.free(unsafe.Pointer(secretC))

	var nativeErr C.kf_sdk_error
	return check(C.kf_sdk_client_create_challenger(handle, nameC, secretC, &nativeErr), &nativeErr)
}

// Login logs in and keeps the session.
func (c *Client) Login(name, secret string) (Session, error) {
	handle, err := c.require()
	if err != nil {
		return Session{}, err
	}
	nameC := C.CString(name)
	defer C.free(unsafe.Pointer(nameC))
	secretC := C.CString(secret)
	defer C.free(unsafe.Pointer(secretC))

	var native C.kf_sdk_session
	var nativeErr C.kf_sdk_error
	if status := C.kf_sdk_client_login(handle, nameC, secretC, &native, &nativeErr); status != 0 {
		return Session{}, sdkError(&nativeErr)
	}
	return sessionFromC(&native), nil
}

// LobbyJoin marks the challenger ready and waits for an opponent - a long poll.
func (c *Client) LobbyJoin() (LobbyJoin, error) {
	handle, err := c.require()
	if err != nil {
		return LobbyJoin{}, err
	}
	var native C.kf_sdk_lobby_join
	var nativeErr C.kf_sdk_error
	if status := C.kf_sdk_client_lobby_join(handle, &native, &nativeErr); status != 0 {
		return LobbyJoin{}, sdkError(&nativeErr)
	}
	return lobbyJoinFromC(&native), nil
}

// JoinFreeForAll queues the logged-in challenger for 4FFA and long polls for a
// match when ready is true. Pass false to leave the 4FFA queue.
func (c *Client) JoinFreeForAll(ready bool) (LobbyJoin, error) {
	handle, err := c.require()
	if err != nil {
		return LobbyJoin{}, err
	}
	var nativeReady C.int
	if ready {
		nativeReady = 1
	}
	var native C.kf_sdk_lobby_join
	var nativeErr C.kf_sdk_error
	status := C.kf_sdk_client_4ffa_join(handle, nativeReady, &native, &nativeErr)
	runtime.KeepAlive(c)
	if status != 0 {
		return LobbyJoin{}, sdkError(&nativeErr)
	}
	return lobbyJoinFromC(&native), nil
}

type OpenDuel struct {
	ID         string
	Challenger string
	OpenedAt   string
}

func openDuelFromC(native *C.kf_sdk_open_duel) OpenDuel {
	return OpenDuel{C.GoString(&native.id[0]), C.GoString(&native.challenger[0]), C.GoString(&native.opened_at[0])}
}

func (c *Client) ListDuels() ([]OpenDuel, error) {
	handle, err := c.require()
	if err != nil {
		return nil, err
	}
	var native *C.kf_sdk_open_duel
	var count C.size_t
	var nativeErr C.kf_sdk_error
	if C.kf_sdk_client_duel_list(handle, &native, &count, &nativeErr) != 0 {
		return nil, sdkError(&nativeErr)
	}
	defer C.kf_sdk_duel_list_free(native)
	rows := unsafe.Slice(native, int(count))
	duels := make([]OpenDuel, len(rows))
	for index := range rows {
		duels[index] = openDuelFromC(&rows[index])
	}
	return duels, nil
}

func (c *Client) OpenDuel() (OpenDuel, error) {
	handle, err := c.require()
	if err != nil {
		return OpenDuel{}, err
	}
	var native C.kf_sdk_open_duel
	var nativeErr C.kf_sdk_error
	if C.kf_sdk_client_duel_open(handle, &native, &nativeErr) != 0 {
		return OpenDuel{}, sdkError(&nativeErr)
	}
	return openDuelFromC(&native), nil
}

func (c *Client) JoinDuel(id string) (LobbyJoin, error)    { return c.enterDuel(id, false) }
func (c *Client) WaitForDuel(id string) (LobbyJoin, error) { return c.enterDuel(id, true) }

func (c *Client) enterDuel(id string, wait bool) (LobbyJoin, error) {
	handle, err := c.require()
	if err != nil {
		return LobbyJoin{}, err
	}
	duelID := C.CString(id)
	defer C.free(unsafe.Pointer(duelID))
	var native C.kf_sdk_lobby_join
	var nativeErr C.kf_sdk_error
	var status C.int
	if wait {
		status = C.kf_sdk_client_duel_wait(handle, duelID, &native, &nativeErr)
	} else {
		status = C.kf_sdk_client_duel_join(handle, duelID, &native, &nativeErr)
	}
	if status != 0 {
		return LobbyJoin{}, sdkError(&nativeErr)
	}
	return lobbyJoinFromC(&native), nil
}

// LobbyStatus reads the lobby.
func (c *Client) LobbyStatus() (LobbyStatus, error) {
	handle, err := c.require()
	if err != nil {
		return LobbyStatus{}, err
	}
	var native C.kf_sdk_lobby_status
	var nativeErr C.kf_sdk_error
	if status := C.kf_sdk_client_lobby_status(handle, &native, &nativeErr); status != 0 {
		return LobbyStatus{}, sdkError(&nativeErr)
	}
	return lobbyStatusFromC(&native), nil
}

// MatchRosterJSON reads roster-aware match state as raw JSON. The returned
// string is owned by Go; callers do not need to free it.
func (c *Client) MatchRosterJSON(matchID string) (string, error) {
	handle, err := c.require()
	if err != nil {
		return "", err
	}
	id := C.CString(matchID)
	defer C.free(unsafe.Pointer(id))
	var native *C.char
	var nativeErr C.kf_sdk_error
	status := C.kf_sdk_client_match_roster_json(handle, id, &native, &nativeErr)
	runtime.KeepAlive(c)
	if status != 0 {
		return "", sdkError(&nativeErr)
	}
	defer C.kf_sdk_match_roster_json_free(native)
	return C.GoString(native), nil
}

// MatchState reads the state of a match.
func (c *Client) MatchState(matchID string) (MatchState, error) {
	handle, err := c.require()
	if err != nil {
		return MatchState{}, err
	}
	matchIDC := C.CString(matchID)
	defer C.free(unsafe.Pointer(matchIDC))

	var native C.kf_sdk_match_state
	var nativeErr C.kf_sdk_error
	if status := C.kf_sdk_client_match_state(handle, matchIDC, &native, &nativeErr); status != 0 {
		return MatchState{}, sdkError(&nativeErr)
	}
	return matchStateFromC(&native), nil
}

// OpenStream opens the event stream of a match.
func (c *Client) OpenStream(matchID string) (*Stream, error) {
	handle, err := c.require()
	if err != nil {
		return nil, err
	}
	matchIDC := C.CString(matchID)
	defer C.free(unsafe.Pointer(matchIDC))

	var native *C.kf_sdk_stream
	var nativeErr C.kf_sdk_error
	if status := C.kf_sdk_client_open_stream(handle, matchIDC, &native, &nativeErr); status != 0 {
		return nil, sdkError(&nativeErr)
	}
	stream := &Stream{handle: native}
	runtime.SetFinalizer(stream, (*Stream).Destroy)
	return stream, nil
}

// SendCommand sends a command with the session of the client.
func (c *Client) SendCommand(command Command, seq uint32) error {
	handle, err := c.require()
	if err != nil {
		return err
	}
	var nativeErr C.kf_sdk_error
	return check(C.kf_sdk_client_send_command(handle, C.int(command), C.uint32_t(seq), &nativeErr), &nativeErr)
}

// SendCommandAs sends a command with explicit credentials.
func (c *Client) SendCommandAs(name, otpSeedOrCode string, command Command, seq uint32) error {
	handle, err := c.require()
	if err != nil {
		return err
	}
	nameC := C.CString(name)
	defer C.free(unsafe.Pointer(nameC))
	seedC := C.CString(otpSeedOrCode)
	defer C.free(unsafe.Pointer(seedC))

	var nativeErr C.kf_sdk_error
	return check(C.kf_sdk_client_send_command_as(handle, nameC, seedC, C.int(command), C.uint32_t(seq), &nativeErr), &nativeErr)
}
