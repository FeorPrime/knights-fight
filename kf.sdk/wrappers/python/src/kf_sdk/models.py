"""The models of the kf.sdk C ABI.

Every model converts to and from the ABI's struct: the ``char[N]`` fields
become ``str`` (decoded, NUL-trimmed) and the ``int`` flags become ``bool``.

The wrapper owns no state of its own - it only carries what the ABI says.
"""

from __future__ import annotations

from dataclasses import dataclass, field
from enum import IntEnum

from . import _ffi
from ._ffi import (
    KfSdkBonus,
    KfSdkEvent,
    KfSdkFighter,
    KfSdkFrame,
    KfSdkLobbyJoin,
    KfSdkLobbyPlayer,
    KfSdkLobbyStatus,
    KfSdkMatchState,
    KfSdkPosition,
    KfSdkSession,
)


class Direction(IntEnum):
    """The cardinal directions - the ABI's ``kf_sdk_direction``."""

    NORTH = 0
    EAST = 1
    SOUTH = 2
    WEST = 3


class MainWeapon(IntEnum):
    """The main weapons - the ABI's ``kf_sdk_main_weapon``."""

    SWORD = 0
    SPEAR = 1
    BOW = 2


class OffhandItem(IntEnum):
    """The offhand items - the ABI's ``kf_sdk_offhand_item``."""

    SHIELD = 0
    HAMMER = 1
    GRAPPLING_HOOK = 2


class BonusType(IntEnum):
    """The bonus entities - the ABI's ``kf_sdk_bonus_type``."""

    HEART = 0
    HORSE = 1
    REVERSE = 2
    RING = 3
    TP = 4
    BOLT = 5
    STORM = 6


class Command(IntEnum):
    """The five commands of the game protocol - the ABI's ``kf_sdk_command``."""

    MOVE = 0
    TURN_LEFT = 1
    TURN_RIGHT = 2
    HIT_MAIN = 3
    HIT_OFF = 4


def _to_bytes(text: str, size: int) -> bytes:
    """The text as the ABI's buffer: cut at the end and NUL-terminated."""
    data = text.encode('utf-8')[: size - 1]
    return data.ljust(size - 1, b'\0') + b'\0'


def _to_text(raw: bytes) -> str:
    """The ABI's buffer as text, up to the first NUL."""
    if not raw:
        return ''
    return raw.split(b'\0', 1)[0].decode('utf-8', errors='replace')


def _known(enum_type, value: int):
    """The enum member of a value, or the value itself when it is unknown."""
    try:
        return enum_type(value)
    except ValueError:
        return value


@dataclass
class Config:
    """Where the API lives and where the game protocol listens."""

    base_url: str = 'http://localhost:5000/api'
    udp_host: str = '127.0.0.1'
    udp_port: int = 5050

    def to_native(self) -> _ffi.KfSdkConfig:
        native = _ffi.KfSdkConfig()
        native.base_url = _to_bytes(self.base_url, 256)
        native.udp_host = _to_bytes(self.udp_host, 64)
        native.udp_port = self.udp_port
        return native


@dataclass
class Session:
    """What a fight needs: the name, the bearer token and the OTP seed."""

    name: str = ''
    jwt: str = ''
    otp_seed: str = ''
    udp_host: str = ''

    @classmethod
    def from_native(cls, native: KfSdkSession) -> 'Session':
        return cls(
            name=_to_text(native.name),
            jwt=_to_text(native.jwt),
            otp_seed=_to_text(native.otp_seed),
            udp_host=_to_text(native.udp_host),
        )


@dataclass
class Position:
    """A square of the battlefield."""

    x: int = 0
    y: int = 0

    def to_native(self) -> KfSdkPosition:
        return KfSdkPosition(self.x, self.y)

    @classmethod
    def from_native(cls, native: KfSdkPosition) -> 'Position':
        return cls(native.x, native.y)


@dataclass
class Fighter:
    """The state of one fighter."""

    id: str = ''
    name: str = ''
    position: Position = field(default_factory=Position)
    direction: int = Direction.NORTH
    hit_points: int = 0
    max_hit_points: int = 0
    is_alive: bool = False
    is_shield_active: bool = False
    main_weapon: int = MainWeapon.SWORD
    offhand_item: int = OffhandItem.SHIELD
    active_bonuses: list[str] = field(default_factory=list)
    buffered_moves_count: int = 0

    def to_native(self) -> KfSdkFighter:
        native = KfSdkFighter()
        native.id = _to_bytes(self.id, 64)
        native.name = _to_bytes(self.name, 128)
        native.position = self.position.to_native()
        native.direction = int(self.direction)
        native.hit_points = self.hit_points
        native.max_hit_points = self.max_hit_points
        native.is_alive = 1 if self.is_alive else 0
        native.is_shield_active = 1 if self.is_shield_active else 0
        native.main_weapon = int(self.main_weapon)
        native.offhand_item = int(self.offhand_item)
        native.active_bonus_count = min(len(self.active_bonuses), 8)
        for index in range(native.active_bonus_count):
            native.active_bonuses[index] = _to_bytes(self.active_bonuses[index], 32)
        native.buffered_moves_count = self.buffered_moves_count
        return native

    @classmethod
    def from_native(cls, native: KfSdkFighter) -> 'Fighter':
        bonuses = [
            _to_text(native.active_bonuses[index])
            for index in range(min(native.active_bonus_count, 8))
        ]
        return cls(
            id=_to_text(native.id),
            name=_to_text(native.name),
            position=Position.from_native(native.position),
            direction=_known(Direction, native.direction),
            hit_points=native.hit_points,
            max_hit_points=native.max_hit_points,
            is_alive=bool(native.is_alive),
            is_shield_active=bool(native.is_shield_active),
            main_weapon=_known(MainWeapon, native.main_weapon),
            offhand_item=_known(OffhandItem, native.offhand_item),
            active_bonuses=bonuses,
            buffered_moves_count=native.buffered_moves_count,
        )


@dataclass
class Bonus:
    """The state of one bonus entity on the battlefield."""

    id: str = ''
    type: int = BonusType.HEART
    position: Position = field(default_factory=Position)
    hit_points: int = 0
    is_collected: bool = False
    is_destroyed: bool = False

    def to_native(self) -> KfSdkBonus:
        native = KfSdkBonus()
        native.id = _to_bytes(self.id, 64)
        native.type = int(self.type)
        native.position = self.position.to_native()
        native.hit_points = self.hit_points
        native.is_collected = 1 if self.is_collected else 0
        native.is_destroyed = 1 if self.is_destroyed else 0
        return native

    @classmethod
    def from_native(cls, native: KfSdkBonus) -> 'Bonus':
        return cls(
            id=_to_text(native.id),
            type=_known(BonusType, native.type),
            position=Position.from_native(native.position),
            hit_points=native.hit_points,
            is_collected=bool(native.is_collected),
            is_destroyed=bool(native.is_destroyed),
        )


@dataclass
class MatchState:
    """The whole state of a match at one point in time."""

    match_id: str = ''
    status: str = ''
    winner: str = ''
    turn_number: int = 0
    bounds_min: Position = field(default_factory=Position)
    bounds_max: Position = field(default_factory=Position)
    fighter1: Fighter = field(default_factory=Fighter)
    fighter2: Fighter = field(default_factory=Fighter)
    bonuses: list[Bonus] = field(default_factory=list)

    def to_native(self) -> KfSdkMatchState:
        native = KfSdkMatchState()
        native.match_id = _to_bytes(self.match_id, 64)
        native.status = _to_bytes(self.status, 32)
        native.winner = _to_bytes(self.winner, 64)
        native.turn_number = self.turn_number
        native.bounds_min = self.bounds_min.to_native()
        native.bounds_max = self.bounds_max.to_native()
        native.fighter1 = self.fighter1.to_native()
        native.fighter2 = self.fighter2.to_native()
        native.bonus_count = min(len(self.bonuses), 16)
        for index in range(native.bonus_count):
            native.bonuses[index] = self.bonuses[index].to_native()
        return native

    @classmethod
    def from_native(cls, native: KfSdkMatchState) -> 'MatchState':
        bonuses = [
            Bonus.from_native(native.bonuses[index])
            for index in range(min(native.bonus_count, 16))
        ]
        return cls(
            match_id=_to_text(native.match_id),
            status=_to_text(native.status),
            winner=_to_text(native.winner),
            turn_number=native.turn_number,
            bounds_min=Position.from_native(native.bounds_min),
            bounds_max=Position.from_native(native.bounds_max),
            fighter1=Fighter.from_native(native.fighter1),
            fighter2=Fighter.from_native(native.fighter2),
            bonuses=bonuses,
        )


@dataclass
class Event:
    """One thing that happened during a turn."""

    event_type: str = ''
    description: str = ''
    subject_id: str = ''
    position: Position | None = None
    value: int | None = None

    def to_native(self) -> KfSdkEvent:
        native = KfSdkEvent()
        native.event_type = _to_bytes(self.event_type, 48)
        native.description = _to_bytes(self.description, 256)
        native.subject_id = _to_bytes(self.subject_id, 64)
        if self.position is not None:
            native.has_position = 1
            native.position = self.position.to_native()
        if self.value is not None:
            native.has_value = 1
            native.value = self.value
        return native

    @classmethod
    def from_native(cls, native: KfSdkEvent) -> 'Event':
        position = Position.from_native(native.position) if native.has_position else None
        return cls(
            event_type=_to_text(native.event_type),
            description=_to_text(native.description),
            subject_id=_to_text(native.subject_id),
            position=position,
            value=native.value if native.has_value else None,
        )


@dataclass
class Frame:
    """One frame of the match stream."""

    has_frame: bool = True
    match_id: str = ''
    kind: int = 0
    turn_number: int = 0
    events: list[Event] = field(default_factory=list)
    state: MatchState = field(default_factory=MatchState)

    def to_native(self) -> KfSdkFrame:
        native = KfSdkFrame()
        native.has_frame = 1 if self.has_frame else 0
        native.match_id = _to_bytes(self.match_id, 64)
        native.kind = self.kind
        native.turn_number = self.turn_number
        native.event_count = min(len(self.events), 32)
        for index in range(native.event_count):
            native.events[index] = self.events[index].to_native()
        native.state = self.state.to_native()
        return native

    @classmethod
    def from_native(cls, native: KfSdkFrame) -> 'Frame':
        events = [
            Event.from_native(native.events[index])
            for index in range(min(native.event_count, 32))
        ]
        return cls(
            has_frame=bool(native.has_frame),
            match_id=_to_text(native.match_id),
            kind=native.kind,
            turn_number=native.turn_number,
            events=events,
            state=MatchState.from_native(native.state),
        )


@dataclass
class LobbyPlayer:
    """One challenger the lobby reports."""

    name: str = ''
    is_ready: bool = False
    status: str = ''
    last_active: str = ''
    ready_since: str = ''
    avatar_url: str = ''
    match_id: str = ''
    opponent: str = ''

    @classmethod
    def from_native(cls, native: KfSdkLobbyPlayer) -> 'LobbyPlayer':
        return cls(
            name=_to_text(native.name),
            is_ready=bool(native.is_ready),
            status=_to_text(native.status),
            last_active=_to_text(native.last_active),
            ready_since=_to_text(native.ready_since),
            avatar_url=_to_text(native.avatar_url),
            match_id=_to_text(native.match_id),
            opponent=_to_text(native.opponent),
        )


@dataclass
class LobbyStatus:
    """What the lobby reports."""

    waiting_count: int = 0
    queue: list[str] = field(default_factory=list)
    players: list[LobbyPlayer] = field(default_factory=list)

    @classmethod
    def from_native(cls, native: KfSdkLobbyStatus) -> 'LobbyStatus':
        queue = [
            _to_text(native.queue[index])
            for index in range(min(native.queue_count, 8))
        ]
        players = [
            LobbyPlayer.from_native(native.players[index])
            for index in range(min(native.player_count, 16))
        ]
        return cls(
            waiting_count=native.waiting_count,
            queue=queue,
            players=players,
        )


@dataclass
class OpenDuel:
    id: str
    challenger: str
    opened_at: str

    @classmethod
    def from_native(cls, native):
        return cls(_to_text(native.id), _to_text(native.challenger), _to_text(native.opened_at))


@dataclass(frozen=True)
class LobbyJoin:
    """What the lobby's long poll answers."""

    success: bool = False
    message: str = ''
    match_id: str = ''
    opponent: str = ''

    @classmethod
    def from_native(cls, native: KfSdkLobbyJoin) -> 'LobbyJoin':
        return cls(
            success=bool(native.success),
            message=_to_text(native.message),
            match_id=_to_text(native.match_id),
            opponent=_to_text(native.opponent),
        )
