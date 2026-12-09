package kfsdk

import (
	"encoding/json"
	"errors"
	"io"
	"net/http"
	"net/http/httptest"
	"testing"
)

func sampleFighter(name string) Fighter {
	return Fighter{
		ID:                 name,
		Name:               name,
		Position:           Position{X: 1, Y: 2},
		Direction:          DirectionNorth,
		HitPoints:          3,
		MaxHitPoints:       3,
		IsAlive:            true,
		IsShieldActive:     false,
		MainWeapon:         WeaponSword,
		OffhandItem:        OffhandShield,
		ActiveBonuses:      []string{},
		BufferedMovesCount: 0,
	}
}

func sampleState() MatchState {
	return MatchState{
		MatchID:    "match-1",
		Status:     "InProgress",
		Winner:     "",
		TurnNumber: 3,
		BoundsMin:  Position{X: 0, Y: 0},
		BoundsMax:  Position{X: 19, Y: 19},
		Fighter1:   sampleFighter("bot"),
		Fighter2:   sampleFighter("foe"),
		Bonuses:    []Bonus{},
	}
}

func TestAbiVersion(t *testing.T) {
	if version := AbiVersion(); version < 1 {
		t.Fatalf("the ABI revision is %d", version)
	}
}

func TestOpenClose(t *testing.T) {
	client, err := Open(DefaultConfig())
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	client.Close()
	client.Close() // closing twice is safe
}

func TestJoinFreeForAllRequiresLogin(t *testing.T) {
	client, err := Open(DefaultConfig())
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer client.Close()

	for _, ready := range []bool{true, false} {
		joined, err := client.JoinFreeForAll(ready)
		var sdkErr *SdkError
		if !errors.As(err, &sdkErr) || sdkErr.Code != StatusUnauthorised || joined != (LobbyJoin{}) {
			t.Fatalf("ready=%t: want empty result and Unauthorised, got %+v, %v", ready, joined, err)
		}
	}
}

func TestMatchRosterJSON(t *testing.T) {
	const body = `{"matchId":"four","fighters":[{"id":"one"},{"id":"two"},{"id":"three"},{"id":"four"}]}`
	server := httptest.NewServer(http.HandlerFunc(func(response http.ResponseWriter, request *http.Request) {
		if request.Method != http.MethodGet || request.URL.Query().Get("roster") != "1" {
			http.Error(response, "expected a roster GET", http.StatusBadRequest)
			return
		}
		if request.URL.Path != "/api/match/four/state" {
			http.NotFound(response, request)
			return
		}
		response.Header().Set("Content-Type", "application/json")
		_, _ = io.WriteString(response, body)
	}))
	defer server.Close()

	config := DefaultConfig()
	config.BaseURL = server.URL + "/api"
	client, err := Open(config)
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer client.Close()

	got, err := client.MatchRosterJSON("four")
	if err != nil || got != body {
		t.Fatalf("want unmodified roster JSON, got %q, %v", got, err)
	}

	got, err = client.MatchRosterJSON("missing")
	var sdkErr *SdkError
	if !errors.As(err, &sdkErr) || sdkErr.Code != StatusNotFound || sdkErr.HTTPStatus != 404 || got != "" {
		t.Fatalf("want empty result and NotFound (404), got %q, %v", got, err)
	}

	client.Close()
	if _, err := client.MatchRosterJSON("four"); !errors.As(err, &sdkErr) || sdkErr.Code != StatusProtocol {
		t.Fatalf("closed client: want Protocol, got %v", err)
	}
}

func TestTransportFailure(t *testing.T) {
	config := DefaultConfig()
	config.BaseURL = "http://127.0.0.1:1/api"

	client, err := Open(config)
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer client.Close()

	_, err = client.MatchState("any")
	var sdkErr *SdkError
	if !errors.As(err, &sdkErr) {
		t.Fatalf("want *SdkError, got %v", err)
	}
	if sdkErr.Code != StatusTransport {
		t.Fatalf("want Transport, got %s: %s", sdkErr.Code, sdkErr.Message)
	}
}

func TestStreamTransport(t *testing.T) {
	config := DefaultConfig()
	config.BaseURL = "http://127.0.0.1:1/api"

	client, err := Open(config)
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	defer client.Close()

	stream, err := client.OpenStream("any")
	if err != nil {
		var sdkErr *SdkError
		if !errors.As(err, &sdkErr) || sdkErr.Code != StatusTransport {
			t.Fatalf("want a transport error, got %v", err)
		}
		return
	}
	defer stream.Destroy()

	_, err = stream.Next(100)
	var sdkErr *SdkError
	if !errors.As(err, &sdkErr) {
		t.Fatalf("want *SdkError, got %v", err)
	}
	if sdkErr.Code != StatusTransport {
		t.Fatalf("want Transport, got %s: %s", sdkErr.Code, sdkErr.Message)
	}
}

func TestJSONRoundTrip(t *testing.T) {
	text, err := MatchStateToJSON(sampleState())
	if err != nil {
		t.Fatalf("to json: %v", err)
	}

	var value map[string]any
	if err := json.Unmarshal([]byte(text), &value); err != nil {
		t.Fatalf("the answer is not JSON: %v", err)
	}
	if value["matchId"] != "match-1" {
		t.Fatalf("matchId = %v", value["matchId"])
	}
	if value["status"] != "InProgress" {
		t.Fatalf("status = %v", value["status"])
	}
	if value["turnNumber"] != float64(3) {
		t.Fatalf("turnNumber = %v", value["turnNumber"])
	}
}

func TestFrameJSON(t *testing.T) {
	frame := Frame{
		HasFrame:   true,
		MatchID:    "match-1",
		Kind:       1,
		TurnNumber: 4,
		Events:     []Event{},
		State:      sampleState(),
	}
	text, err := FrameToJSON(frame)
	if err != nil {
		t.Fatalf("to json: %v", err)
	}
	var value map[string]any
	if err := json.Unmarshal([]byte(text), &value); err != nil {
		t.Fatalf("the answer is not JSON: %v", err)
	}
	if value["turnNumber"] != float64(4) {
		t.Fatalf("turnNumber = %v", value["turnNumber"])
	}
}

func TestCommandValues(t *testing.T) {
	cases := []struct {
		command Command
		value   int32
		name    string
	}{
		{CommandMove, 0, "move"},
		{CommandTurnLeft, 1, "turn left"},
		{CommandTurnRight, 2, "turn right"},
		{CommandHitMain, 3, "hit_main"},
		{CommandHitOff, 4, "hit_off"},
	}
	for _, c := range cases {
		if int32(c.command) != c.value {
			t.Fatalf("%s is %d, want %d", c.name, c.command, c.value)
		}
		if c.command.String() != c.name {
			t.Fatalf("%d is %q, want %q", c.command, c.command.String(), c.name)
		}
	}
}

func TestErrorMapping(t *testing.T) {
	for value := 0; value <= 9; value++ {
		status := Status(value)
		if status.String() == "Unknown" {
			t.Fatalf("status %d has no name", value)
		}
	}
}

func TestLayout(t *testing.T) {
	// The numbers the C compiler reports for kf_sdk_types.h.
	if MatchStateSize != 2576 {
		t.Fatalf("match state is %d bytes", MatchStateSize)
	}
	if FrameSize != 15072 {
		t.Fatalf("frame is %d bytes", FrameSize)
	}
	if MatchStateFighter1Offset != 180 {
		t.Fatalf("fighter1 is at %d", MatchStateFighter1Offset)
	}
	if MatchStateBonusesOffset != 1168 {
		t.Fatalf("bonuses are at %d", MatchStateBonusesOffset)
	}
	if FrameStateOffset != 12496 {
		t.Fatalf("frame state is at %d", FrameStateOffset)
	}
}

func TestErrorString(t *testing.T) {
	err := &SdkError{Code: StatusConflict, HTTPStatus: 409, Message: "You are already in match 1."}
	text := err.Error()
	if text == "" || !contains(text, "Conflict") || !contains(text, "409") {
		t.Fatalf("unexpected error text: %q", text)
	}
}

func contains(haystack, needle string) bool {
	return len(needle) == 0 || (len(haystack) >= len(needle) && indexOf(haystack, needle) >= 0)
}

func indexOf(haystack, needle string) int {
	for index := 0; index+len(needle) <= len(haystack); index++ {
		if haystack[index:index+len(needle)] == needle {
			return index
		}
	}
	return -1
}
