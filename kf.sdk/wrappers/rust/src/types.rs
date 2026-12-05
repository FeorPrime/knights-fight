//! The wrapper's models and their conversion to and from the ABI's structs.
//!
//! The `char[N]` fields become `String` and the `int` flags become `bool`, so
//! a bot never handles a fixed buffer itself.

use crate::ffi;
use std::os::raw::c_char;

/// The five commands of the game protocol.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Command {
    Move,
    TurnLeft,
    TurnRight,
    HitMain,
    HitOff,
}

impl Command {
    pub fn as_i32(self) -> i32 {
        match self {
            Command::Move => 0,
            Command::TurnLeft => 1,
            Command::TurnRight => 2,
            Command::HitMain => 3,
            Command::HitOff => 4,
        }
    }
}

/// A value the ABI knows, or the raw number when it does not.
macro_rules! value_enum {
    ($name:ident { $($variant:ident = $value:expr),+ $(,)? }) => {
        #[derive(Debug, Clone, Copy, PartialEq, Eq)]
        pub enum $name {
            $($variant),+,
            Unknown(i32),
        }

        impl $name {
            pub fn from_i32(value: i32) -> Self {
                match value {
                    $($value => $name::$variant),+,
                    other => $name::Unknown(other),
                }
            }

            pub fn as_i32(self) -> i32 {
                match self {
                    $($name::$variant => $value),+,
                    $name::Unknown(other) => other,
                }
            }
        }
    };
}

value_enum!(Direction { North = 0, East = 1, South = 2, West = 3 });
value_enum!(MainWeapon { Sword = 0, Spear = 1, Bow = 2 });
value_enum!(OffhandItem { Shield = 0, Hammer = 1, GrapplingHook = 2 });
value_enum!(BonusType {
    Heart = 0,
    Horse = 1,
    Reverse = 2,
    Ring = 3,
    Tp = 4,
    Bolt = 5,
    Storm = 6,
});

#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct Position {
    pub x: i32,
    pub y: i32,
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Config {
    pub base_url: String,
    pub udp_host: String,
    pub udp_port: i32,
}

impl Default for Config {
    fn default() -> Self {
        Self {
            base_url: "http://localhost:5000/api".to_string(),
            udp_host: "127.0.0.1".to_string(),
            udp_port: 5050,
        }
    }
}

impl Config {
    pub(crate) fn to_native(&self) -> ffi::KfSdkConfig {
        ffi::KfSdkConfig {
            base_url: ffi::to_array(&self.base_url),
            udp_host: ffi::to_array(&self.udp_host),
            udp_port: self.udp_port,
        }
    }
}

#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Session {
    pub name: String,
    pub jwt: String,
    pub otp_seed: String,
    pub udp_host: String,
}

impl Session {
    pub(crate) fn from_native(native: &ffi::KfSdkSession) -> Self {
        Self {
            name: ffi::from_array(&native.name),
            jwt: ffi::from_array(&native.jwt),
            otp_seed: ffi::from_array(&native.otp_seed),
            udp_host: ffi::from_array(&native.udp_host),
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Fighter {
    pub id: String,
    pub name: String,
    pub position: Position,
    pub direction: Direction,
    pub hit_points: i32,
    pub max_hit_points: i32,
    pub is_alive: bool,
    pub is_shield_active: bool,
    pub main_weapon: MainWeapon,
    pub offhand_item: OffhandItem,
    pub active_bonuses: Vec<String>,
    pub buffered_moves_count: i32,
}

impl Fighter {
    pub(crate) fn from_native(native: &ffi::KfSdkFighter) -> Self {
        let count = native.active_bonus_count.clamp(0, 8) as usize;
        let active_bonuses = (0..count)
            .map(|index| ffi::from_array(&native.active_bonuses[index]))
            .collect();
        Self {
            id: ffi::from_array(&native.id),
            name: ffi::from_array(&native.name),
            position: Position {
                x: native.position.x,
                y: native.position.y,
            },
            direction: Direction::from_i32(native.direction),
            hit_points: native.hit_points,
            max_hit_points: native.max_hit_points,
            is_alive: native.is_alive != 0,
            is_shield_active: native.is_shield_active != 0,
            main_weapon: MainWeapon::from_i32(native.main_weapon),
            offhand_item: OffhandItem::from_i32(native.offhand_item),
            active_bonuses,
            buffered_moves_count: native.buffered_moves_count,
        }
    }

    pub(crate) fn to_native(&self) -> ffi::KfSdkFighter {
        let mut active_bonuses = [[0 as c_char; 32]; 8];
        for (index, bonus) in self.active_bonuses.iter().take(8).enumerate() {
            active_bonuses[index] = ffi::to_array(bonus);
        }
        ffi::KfSdkFighter {
            id: ffi::to_array(&self.id),
            name: ffi::to_array(&self.name),
            position: ffi::KfSdkPosition {
                x: self.position.x,
                y: self.position.y,
            },
            direction: self.direction.as_i32(),
            hit_points: self.hit_points,
            max_hit_points: self.max_hit_points,
            is_alive: i32::from(self.is_alive),
            is_shield_active: i32::from(self.is_shield_active),
            main_weapon: self.main_weapon.as_i32(),
            offhand_item: self.offhand_item.as_i32(),
            active_bonus_count: self.active_bonuses.len().min(8) as i32,
            active_bonuses,
            buffered_moves_count: self.buffered_moves_count,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Bonus {
    pub id: String,
    pub bonus_type: BonusType,
    pub position: Position,
    pub hit_points: i32,
    pub is_collected: bool,
    pub is_destroyed: bool,
}

impl Bonus {
    pub(crate) fn from_native(native: &ffi::KfSdkBonus) -> Self {
        Self {
            id: ffi::from_array(&native.id),
            bonus_type: BonusType::from_i32(native.bonus_type),
            position: Position {
                x: native.position.x,
                y: native.position.y,
            },
            hit_points: native.hit_points,
            is_collected: native.is_collected != 0,
            is_destroyed: native.is_destroyed != 0,
        }
    }

    pub(crate) fn to_native(&self) -> ffi::KfSdkBonus {
        ffi::KfSdkBonus {
            id: ffi::to_array(&self.id),
            bonus_type: self.bonus_type.as_i32(),
            position: ffi::KfSdkPosition {
                x: self.position.x,
                y: self.position.y,
            },
            hit_points: self.hit_points,
            is_collected: i32::from(self.is_collected),
            is_destroyed: i32::from(self.is_destroyed),
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct MatchState {
    pub match_id: String,
    pub status: String,
    pub winner: String,
    pub turn_number: i32,
    pub bounds_min: Position,
    pub bounds_max: Position,
    pub fighter1: Fighter,
    pub fighter2: Fighter,
    pub bonuses: Vec<Bonus>,
}

impl MatchState {
    pub(crate) fn from_native(native: &ffi::KfSdkMatchState) -> Self {
        let count = native.bonus_count.clamp(0, 16) as usize;
        let bonuses = (0..count)
            .map(|index| Bonus::from_native(&native.bonuses[index]))
            .collect();
        Self {
            match_id: ffi::from_array(&native.match_id),
            status: ffi::from_array(&native.status),
            winner: ffi::from_array(&native.winner),
            turn_number: native.turn_number,
            bounds_min: Position {
                x: native.bounds_min.x,
                y: native.bounds_min.y,
            },
            bounds_max: Position {
                x: native.bounds_max.x,
                y: native.bounds_max.y,
            },
            fighter1: Fighter::from_native(&native.fighter1),
            fighter2: Fighter::from_native(&native.fighter2),
            bonuses,
        }
    }

    pub(crate) fn to_native(&self) -> ffi::KfSdkMatchState {
        let mut bonuses: [ffi::KfSdkBonus; 16] = ffi::zeroed();
        for (index, bonus) in self.bonuses.iter().take(16).enumerate() {
            bonuses[index] = bonus.to_native();
        }
        ffi::KfSdkMatchState {
            match_id: ffi::to_array(&self.match_id),
            status: ffi::to_array(&self.status),
            winner: ffi::to_array(&self.winner),
            turn_number: self.turn_number,
            bounds_min: ffi::KfSdkPosition {
                x: self.bounds_min.x,
                y: self.bounds_min.y,
            },
            bounds_max: ffi::KfSdkPosition {
                x: self.bounds_max.x,
                y: self.bounds_max.y,
            },
            fighter1: self.fighter1.to_native(),
            fighter2: self.fighter2.to_native(),
            bonus_count: self.bonuses.len().min(16) as i32,
            bonuses,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Event {
    pub event_type: String,
    pub description: String,
    pub subject_id: String,
    pub has_position: bool,
    pub position: Position,
    pub has_value: bool,
    pub value: i32,
}

impl Event {
    pub(crate) fn from_native(native: &ffi::KfSdkEvent) -> Self {
        Self {
            event_type: ffi::from_array(&native.event_type),
            description: ffi::from_array(&native.description),
            subject_id: ffi::from_array(&native.subject_id),
            has_position: native.has_position != 0,
            position: Position {
                x: native.position.x,
                y: native.position.y,
            },
            has_value: native.has_value != 0,
            value: native.value,
        }
    }

    pub(crate) fn to_native(&self) -> ffi::KfSdkEvent {
        ffi::KfSdkEvent {
            event_type: ffi::to_array(&self.event_type),
            description: ffi::to_array(&self.description),
            subject_id: ffi::to_array(&self.subject_id),
            has_position: i32::from(self.has_position),
            position: ffi::KfSdkPosition {
                x: self.position.x,
                y: self.position.y,
            },
            has_value: i32::from(self.has_value),
            value: self.value,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Frame {
    pub has_frame: bool,
    pub match_id: String,
    pub kind: i32,
    pub turn_number: i32,
    pub events: Vec<Event>,
    pub state: MatchState,
}

impl Frame {
    pub fn is_state(&self) -> bool {
        self.kind == 0
    }

    pub fn is_turn(&self) -> bool {
        self.kind == 1
    }

    pub(crate) fn from_native(native: &ffi::KfSdkFrame) -> Self {
        let count = native.event_count.clamp(0, 32) as usize;
        let events = (0..count)
            .map(|index| Event::from_native(&native.events[index]))
            .collect();
        Self {
            has_frame: native.has_frame != 0,
            match_id: ffi::from_array(&native.match_id),
            kind: native.kind,
            turn_number: native.turn_number,
            events,
            state: MatchState::from_native(&native.state),
        }
    }

    pub(crate) fn to_native(&self) -> ffi::KfSdkFrame {
        let mut events: [ffi::KfSdkEvent; 32] = ffi::zeroed();
        for (index, event) in self.events.iter().take(32).enumerate() {
            events[index] = event.to_native();
        }
        ffi::KfSdkFrame {
            has_frame: i32::from(self.has_frame),
            match_id: ffi::to_array(&self.match_id),
            kind: self.kind,
            turn_number: self.turn_number,
            event_count: self.events.len().min(32) as i32,
            events,
            state: self.state.to_native(),
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct LobbyPlayer {
    pub name: String,
    pub is_ready: bool,
    pub status: String,
    pub last_active: String,
    pub ready_since: String,
    pub avatar_url: String,
    pub match_id: String,
    pub opponent: String,
}

impl LobbyPlayer {
    pub(crate) fn from_native(native: &ffi::KfSdkLobbyPlayer) -> Self {
        Self {
            name: ffi::from_array(&native.name),
            is_ready: native.is_ready != 0,
            status: ffi::from_array(&native.status),
            last_active: ffi::from_array(&native.last_active),
            ready_since: ffi::from_array(&native.ready_since),
            avatar_url: ffi::from_array(&native.avatar_url),
            match_id: ffi::from_array(&native.match_id),
            opponent: ffi::from_array(&native.opponent),
        }
    }
}

#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct LobbyStatus {
    pub waiting_count: i32,
    pub queue: Vec<String>,
    pub players: Vec<LobbyPlayer>,
}

impl LobbyStatus {
    pub(crate) fn from_native(native: &ffi::KfSdkLobbyStatus) -> Self {
        let queue_count = native.queue_count.clamp(0, 8) as usize;
        let player_count = native.player_count.clamp(0, 16) as usize;
        Self {
            waiting_count: native.waiting_count,
            queue: (0..queue_count)
                .map(|index| ffi::from_array(&native.queue[index]))
                .collect(),
            players: (0..player_count)
                .map(|index| LobbyPlayer::from_native(&native.players[index]))
                .collect(),
        }
    }
}

#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct LobbyJoin {
    pub success: bool,
    pub message: String,
    pub match_id: String,
    pub opponent: String,
}

impl LobbyJoin {
    pub(crate) fn from_native(native: &ffi::KfSdkLobbyJoin) -> Self {
        Self {
            success: native.success != 0,
            message: ffi::from_array(&native.message),
            match_id: ffi::from_array(&native.match_id),
            opponent: ffi::from_array(&native.opponent),
        }
    }
}
