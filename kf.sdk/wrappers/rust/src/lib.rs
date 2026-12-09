//! The KnightFight protocol through the `kf_sdk` C ABI.
//!
//! The crate is a marshalling layer: it holds the ABI's structs, calls the
//! `kf_sdk_*` symbols and carries the answer into Rust's own types. It never
//! re-implements the protocol, never prints and never puts a secret into an
//! error message.
//!
//! The shared library is loaded at runtime: `KF_SDK_LIBRARY` wins, then the
//! platform name, then the SDK's build directory.

pub mod client;
pub mod error;
pub mod ffi;
pub mod types;

pub use client::{abi_version, frame_to_json, match_state_to_json, Client, OpenDuel, Stream};
pub use error::{SdkError, Status};
pub use types::{
    Bonus, BonusType, Command, Config, Direction, Event, Fighter, Frame, LobbyJoin, LobbyPlayer,
    LobbyStatus, MainWeapon, MatchState, OffhandItem, Position, Session,
};

/// Fetches one symbol from the ABI, or a protocol error naming it.
macro_rules! abi_sym {
    ($library:expr, $name:literal, $ty:ty) => {{
        let symbol =
            unsafe { $library.get::<$ty>(concat!($name, "\0").as_bytes()) }.map_err(|error| {
                $crate::SdkError::new(
                    $crate::Status::Protocol,
                    0,
                    format!("The ABI has no {}: {}", $name, error),
                )
            })?;
        *symbol
    }};
}

pub(crate) use abi_sym;
