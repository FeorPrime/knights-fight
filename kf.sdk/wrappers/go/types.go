package kfsdk

/*
#include "kf/sdk/c/kf_sdk.h"
*/
import "C"

import "unsafe"

// Position is a square of the battlefield.
type Position struct {
	X int
	Y int
}

// Config is where the API lives and where the game protocol listens.
type Config struct {
	BaseURL string
	UDPHost string
	UDPPort int
}

// DefaultConfig is the local development setup.
func DefaultConfig() Config {
	return Config{
		BaseURL: "http://localhost:5000/api",
		UDPHost: "127.0.0.1",
		UDPPort: 5050,
	}
}

func (c Config) toC() C.kf_sdk_config {
	var native C.kf_sdk_config
	copyCString(native.base_url[:], c.BaseURL)
	copyCString(native.udp_host[:], c.UDPHost)
	native.udp_port = C.int(c.UDPPort)
	return native
}

// Session is what a fight needs: the name, the bearer token and the OTP seed.
type Session struct {
	Name    string
	JWT     string
	OTPSeed string
	UDPHost string
}

func sessionFromC(native *C.kf_sdk_session) Session {
	return Session{
		Name:    goString(native.name[:]),
		JWT:     goString(native.jwt[:]),
		OTPSeed: goString(native.otp_seed[:]),
		UDPHost: goString(native.udp_host[:]),
	}
}

// The vocabulary of the wire format.
type (
	Direction   int32
	MainWeapon  int32
	OffhandItem int32
	BonusType   int32
	Command     int32
)

const (
	DirectionNorth Direction = iota
	DirectionEast
	DirectionSouth
	DirectionWest
)

const (
	WeaponSword MainWeapon = iota
	WeaponSpear
	WeaponBow
)

const (
	OffhandShield OffhandItem = iota
	OffhandHammer
	OffhandGrapplingHook
)

const (
	BonusHeart BonusType = iota
	BonusHorse
	BonusReverse
	BonusRing
	BonusTP
	BonusBolt
	BonusStorm
)

// The five commands of the game protocol.
const (
	CommandMove Command = iota
	CommandTurnLeft
	CommandTurnRight
	CommandHitMain
	CommandHitOff
)

func (c Command) String() string {
	switch c {
	case CommandMove:
		return "move"
	case CommandTurnLeft:
		return "turn left"
	case CommandTurnRight:
		return "turn right"
	case CommandHitMain:
		return "hit_main"
	case CommandHitOff:
		return "hit_off"
	default:
		return "unknown"
	}
}

// Fighter is one challenger on the board.
type Fighter struct {
	ID                 string
	Name               string
	Position           Position
	Direction          Direction
	HitPoints          int
	MaxHitPoints       int
	IsAlive            bool
	IsShieldActive     bool
	MainWeapon         MainWeapon
	OffhandItem        OffhandItem
	ActiveBonuses      []string
	BufferedMovesCount int
}

func fighterFromC(native *C.kf_sdk_fighter) Fighter {
	count := int(native.active_bonus_count)
	if count < 0 {
		count = 0
	}
	if count > 8 {
		count = 8
	}
	bonuses := make([]string, 0, count)
	for index := 0; index < count; index++ {
		bonuses = append(bonuses, goString(native.active_bonuses[index][:]))
	}
	return Fighter{
		ID:                 goString(native.id[:]),
		Name:               goString(native.name[:]),
		Position:           Position{X: int(native.position.x), Y: int(native.position.y)},
		Direction:          Direction(native.direction),
		HitPoints:          int(native.hit_points),
		MaxHitPoints:       int(native.max_hit_points),
		IsAlive:            native.is_alive != 0,
		IsShieldActive:     native.is_shield_active != 0,
		MainWeapon:         MainWeapon(native.main_weapon),
		OffhandItem:        OffhandItem(native.offhand_item),
		ActiveBonuses:      bonuses,
		BufferedMovesCount: int(native.buffered_moves_count),
	}
}

func (f Fighter) toC() C.kf_sdk_fighter {
	var native C.kf_sdk_fighter
	copyCString(native.id[:], f.ID)
	copyCString(native.name[:], f.Name)
	native.position = C.kf_sdk_position{x: C.int(f.Position.X), y: C.int(f.Position.Y)}
	native.direction = C.int(f.Direction)
	native.hit_points = C.int(f.HitPoints)
	native.max_hit_points = C.int(f.MaxHitPoints)
	native.is_alive = boolToC(f.IsAlive)
	native.is_shield_active = boolToC(f.IsShieldActive)
	native.main_weapon = C.int(f.MainWeapon)
	native.offhand_item = C.int(f.OffhandItem)
	native.active_bonus_count = C.int(min(len(f.ActiveBonuses), 8))
	for index, bonus := range f.ActiveBonuses {
		if index >= 8 {
			break
		}
		copyCString(native.active_bonuses[index][:], bonus)
	}
	native.buffered_moves_count = C.int(f.BufferedMovesCount)
	return native
}

// Bonus is one bonus entity on the battlefield.
type Bonus struct {
	ID          string
	Type        BonusType
	Position    Position
	HitPoints   int
	IsCollected bool
	IsDestroyed bool
}

func bonusFromC(native *C.kf_sdk_bonus) Bonus {
	return Bonus{
		ID:          goString(native.id[:]),
		Type:        BonusType(native._type),
		Position:    Position{X: int(native.position.x), Y: int(native.position.y)},
		HitPoints:   int(native.hit_points),
		IsCollected: native.is_collected != 0,
		IsDestroyed: native.is_destroyed != 0,
	}
}

func (b Bonus) toC() C.kf_sdk_bonus {
	var native C.kf_sdk_bonus
	copyCString(native.id[:], b.ID)
	native._type = C.int(b.Type)
	native.position = C.kf_sdk_position{x: C.int(b.Position.X), y: C.int(b.Position.Y)}
	native.hit_points = C.int(b.HitPoints)
	native.is_collected = boolToC(b.IsCollected)
	native.is_destroyed = boolToC(b.IsDestroyed)
	return native
}

// MatchState is the whole state of a match at one point in time.
type MatchState struct {
	MatchID    string
	Status     string
	Winner     string
	TurnNumber int
	BoundsMin  Position
	BoundsMax  Position
	Fighter1   Fighter
	Fighter2   Fighter
	Bonuses    []Bonus
}

func matchStateFromC(native *C.kf_sdk_match_state) MatchState {
	count := int(native.bonus_count)
	if count < 0 {
		count = 0
	}
	if count > 16 {
		count = 16
	}
	bonuses := make([]Bonus, 0, count)
	for index := 0; index < count; index++ {
		bonuses = append(bonuses, bonusFromC(&native.bonuses[index]))
	}
	return MatchState{
		MatchID:    goString(native.match_id[:]),
		Status:     goString(native.status[:]),
		Winner:     goString(native.winner[:]),
		TurnNumber: int(native.turn_number),
		BoundsMin:  Position{X: int(native.bounds_min.x), Y: int(native.bounds_min.y)},
		BoundsMax:  Position{X: int(native.bounds_max.x), Y: int(native.bounds_max.y)},
		Fighter1:   fighterFromC(&native.fighter1),
		Fighter2:   fighterFromC(&native.fighter2),
		Bonuses:    bonuses,
	}
}

func (s MatchState) toC() C.kf_sdk_match_state {
	var native C.kf_sdk_match_state
	copyCString(native.match_id[:], s.MatchID)
	copyCString(native.status[:], s.Status)
	copyCString(native.winner[:], s.Winner)
	native.turn_number = C.int(s.TurnNumber)
	native.bounds_min = C.kf_sdk_position{x: C.int(s.BoundsMin.X), y: C.int(s.BoundsMin.Y)}
	native.bounds_max = C.kf_sdk_position{x: C.int(s.BoundsMax.X), y: C.int(s.BoundsMax.Y)}
	native.fighter1 = s.Fighter1.toC()
	native.fighter2 = s.Fighter2.toC()
	native.bonus_count = C.int(min(len(s.Bonuses), 16))
	for index, bonus := range s.Bonuses {
		if index >= 16 {
			break
		}
		native.bonuses[index] = bonus.toC()
	}
	return native
}

// Event is one thing that happened during a turn.
type Event struct {
	EventType   string
	Description string
	SubjectID   string
	HasPosition bool
	Position    Position
	HasValue    bool
	Value       int
}

func eventFromC(native *C.kf_sdk_event) Event {
	return Event{
		EventType:   goString(native.event_type[:]),
		Description: goString(native.description[:]),
		SubjectID:   goString(native.subject_id[:]),
		HasPosition: native.has_position != 0,
		Position:    Position{X: int(native.position.x), Y: int(native.position.y)},
		HasValue:    native.has_value != 0,
		Value:       int(native.value),
	}
}

func (e Event) toC() C.kf_sdk_event {
	var native C.kf_sdk_event
	copyCString(native.event_type[:], e.EventType)
	copyCString(native.description[:], e.Description)
	copyCString(native.subject_id[:], e.SubjectID)
	native.has_position = boolToC(e.HasPosition)
	native.position = C.kf_sdk_position{x: C.int(e.Position.X), y: C.int(e.Position.Y)}
	native.has_value = boolToC(e.HasValue)
	native.value = C.int(e.Value)
	return native
}

// Frame is one frame of the match stream: the state (Kind 0) or a resolved
// turn (Kind 1).
type Frame struct {
	HasFrame   bool
	MatchID    string
	Kind       int
	TurnNumber int
	Events     []Event
	State      MatchState
}

func frameFromC(native *C.kf_sdk_frame) Frame {
	count := int(native.event_count)
	if count < 0 {
		count = 0
	}
	if count > 32 {
		count = 32
	}
	events := make([]Event, 0, count)
	for index := 0; index < count; index++ {
		events = append(events, eventFromC(&native.events[index]))
	}
	return Frame{
		HasFrame:   native.has_frame != 0,
		MatchID:    goString(native.match_id[:]),
		Kind:       int(native.kind),
		TurnNumber: int(native.turn_number),
		Events:     events,
		State:      matchStateFromC(&native.state),
	}
}

func (f Frame) toC() C.kf_sdk_frame {
	var native C.kf_sdk_frame
	native.has_frame = boolToC(f.HasFrame)
	copyCString(native.match_id[:], f.MatchID)
	native.kind = C.int(f.Kind)
	native.turn_number = C.int(f.TurnNumber)
	native.event_count = C.int(min(len(f.Events), 32))
	for index, event := range f.Events {
		if index >= 32 {
			break
		}
		native.events[index] = event.toC()
	}
	native.state = f.State.toC()
	return native
}

// LobbyPlayer is one challenger the lobby reports.
type LobbyPlayer struct {
	Name       string
	IsReady    bool
	Status     string
	LastActive string
	ReadySince string
	AvatarURL  string
	MatchID    string
	Opponent   string
}

func lobbyPlayerFromC(native *C.kf_sdk_lobby_player) LobbyPlayer {
	return LobbyPlayer{
		Name:       goString(native.name[:]),
		IsReady:    native.is_ready != 0,
		Status:     goString(native.status[:]),
		LastActive: goString(native.last_active[:]),
		ReadySince: goString(native.ready_since[:]),
		AvatarURL:  goString(native.avatar_url[:]),
		MatchID:    goString(native.match_id[:]),
		Opponent:   goString(native.opponent[:]),
	}
}

// LobbyStatus is what GET /api/lobby/status reports.
type LobbyStatus struct {
	WaitingCount int
	Queue        []string
	Players      []LobbyPlayer
}

func lobbyStatusFromC(native *C.kf_sdk_lobby_status) LobbyStatus {
	queueCount := int(native.queue_count)
	if queueCount < 0 {
		queueCount = 0
	}
	if queueCount > 8 {
		queueCount = 8
	}
	queue := make([]string, 0, queueCount)
	for index := 0; index < queueCount; index++ {
		queue = append(queue, goString(native.queue[index][:]))
	}

	playerCount := int(native.player_count)
	if playerCount < 0 {
		playerCount = 0
	}
	if playerCount > 16 {
		playerCount = 16
	}
	players := make([]LobbyPlayer, 0, playerCount)
	for index := 0; index < playerCount; index++ {
		players = append(players, lobbyPlayerFromC(&native.players[index]))
	}

	return LobbyStatus{
		WaitingCount: int(native.waiting_count),
		Queue:        queue,
		Players:      players,
	}
}

// LobbyJoin is what the ready request answers.
type LobbyJoin struct {
	Success  bool
	Message  string
	MatchID  string
	Opponent string
}

func lobbyJoinFromC(native *C.kf_sdk_lobby_join) LobbyJoin {
	return LobbyJoin{
		Success:  native.success != 0,
		Message:  goString(native.message[:]),
		MatchID:  goString(native.match_id[:]),
		Opponent: goString(native.opponent[:]),
	}
}

// MatchStateToJSON is the escape hatch for what the structs do not carry.
func MatchStateToJSON(state MatchState) (string, error) {
	native := state.toC()
	buffer := make([]C.char, 16384)
	written := C.kf_sdk_match_state_to_json(&native, &buffer[0], C.size_t(len(buffer)))
	if written <= 0 {
		return "", &SdkError{Code: StatusProtocol, Message: "The state did not fit into the buffer."}
	}
	return C.GoString(&buffer[0]), nil
}

// FrameToJSON is the escape hatch for a frame.
func FrameToJSON(frame Frame) (string, error) {
	native := frame.toC()
	buffer := make([]C.char, 32768)
	written := C.kf_sdk_frame_to_json(&native, &buffer[0], C.size_t(len(buffer)))
	if written <= 0 {
		return "", &SdkError{Code: StatusProtocol, Message: "The frame did not fit into the buffer."}
	}
	return C.GoString(&buffer[0]), nil
}

// The sizes and offsets the C compiler reports for kf_sdk_types.h. They are
// checked by the tests, so a layout change in the header fails the suite.
const (
	MatchStateSize           = uintptr(unsafe.Sizeof(C.kf_sdk_match_state{}))
	FrameSize                = uintptr(unsafe.Sizeof(C.kf_sdk_frame{}))
	MatchStateFighter1Offset = uintptr(unsafe.Offsetof(C.kf_sdk_match_state{}.fighter1))
	MatchStateBonusesOffset  = uintptr(unsafe.Offsetof(C.kf_sdk_match_state{}.bonuses))
	FrameStateOffset         = uintptr(unsafe.Offsetof(C.kf_sdk_frame{}.state))
)

func copyCString(destination []C.char, value string) {
	bytes := []byte(value)
	if len(bytes) > len(destination)-1 {
		bytes = bytes[:len(destination)-1]
	}
	for index := range destination {
		destination[index] = 0
	}
	for index, value := range bytes {
		destination[index] = C.char(value)
	}
}

func goString(raw []C.char) string {
	if len(raw) == 0 {
		return ""
	}
	return C.GoString(&raw[0])
}

func boolToC(value bool) C.int {
	if value {
		return 1
	}
	return 0
}
