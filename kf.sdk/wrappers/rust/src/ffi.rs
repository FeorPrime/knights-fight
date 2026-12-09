//! The C ABI's types and the runtime loader of the shared library.
//!
//! Every struct here mirrors `kf/sdk/c/kf_sdk_types.h` field for field. The
//! layout tests in `tests/wrapper.rs` compare the sizes and offsets with the
//! numbers the C compiler reports, so a change to the header fails the test
//! instead of corrupting memory.

use crate::error::{SdkError, Status};
use libloading::Library;
use std::os::raw::{c_char, c_int, c_void};
use std::path::{Path, PathBuf};
use std::sync::OnceLock;

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkError {
    pub code: c_int,
    pub http_status: c_int,
    pub message: [c_char; 256],
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkConfig {
    pub base_url: [c_char; 256],
    pub udp_host: [c_char; 64],
    pub udp_port: c_int,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkSession {
    pub name: [c_char; 64],
    pub jwt: [c_char; 2048],
    pub otp_seed: [c_char; 64],
    pub udp_host: [c_char; 64],
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkPosition {
    pub x: c_int,
    pub y: c_int,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkFighter {
    pub id: [c_char; 64],
    pub name: [c_char; 128],
    pub position: KfSdkPosition,
    pub direction: c_int,
    pub hit_points: c_int,
    pub max_hit_points: c_int,
    pub is_alive: c_int,
    pub is_shield_active: c_int,
    pub main_weapon: c_int,
    pub offhand_item: c_int,
    pub active_bonus_count: c_int,
    pub active_bonuses: [[c_char; 32]; 8],
    pub buffered_moves_count: c_int,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkBonus {
    pub id: [c_char; 64],
    pub bonus_type: c_int,
    pub position: KfSdkPosition,
    pub hit_points: c_int,
    pub is_collected: c_int,
    pub is_destroyed: c_int,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkMatchState {
    pub match_id: [c_char; 64],
    pub status: [c_char; 32],
    pub winner: [c_char; 64],
    pub turn_number: c_int,
    pub bounds_min: KfSdkPosition,
    pub bounds_max: KfSdkPosition,
    pub fighter1: KfSdkFighter,
    pub fighter2: KfSdkFighter,
    pub bonus_count: c_int,
    pub bonuses: [KfSdkBonus; 16],
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkEvent {
    pub event_type: [c_char; 48],
    pub description: [c_char; 256],
    pub subject_id: [c_char; 64],
    pub has_position: c_int,
    pub position: KfSdkPosition,
    pub has_value: c_int,
    pub value: c_int,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkFrame {
    pub has_frame: c_int,
    pub match_id: [c_char; 64],
    pub kind: c_int,
    pub turn_number: c_int,
    pub event_count: c_int,
    pub events: [KfSdkEvent; 32],
    pub state: KfSdkMatchState,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkLobbyPlayer {
    pub name: [c_char; 64],
    pub is_ready: c_int,
    pub status: [c_char; 32],
    pub last_active: [c_char; 32],
    pub ready_since: [c_char; 32],
    pub avatar_url: [c_char; 256],
    pub match_id: [c_char; 64],
    pub opponent: [c_char; 64],
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkLobbyStatus {
    pub waiting_count: c_int,
    pub queue_count: c_int,
    pub queue: [[c_char; 64]; 8],
    pub player_count: c_int,
    pub players: [KfSdkLobbyPlayer; 16],
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct KfSdkLobbyJoin {
    pub success: c_int,
    pub message: [c_char; 256],
    pub match_id: [c_char; 64],
    pub opponent: [c_char; 64],
}

/// The opaque handles. A caller only ever holds a pointer.
#[repr(C)]
pub struct KfSdkClient {
    _private: [u8; 0],
}

#[repr(C)]
pub struct KfSdkStream {
    _private: [u8; 0],
}

pub type FrameCallback = unsafe extern "C" fn(*const KfSdkFrame, *mut c_void);
pub type ErrorCallback = unsafe extern "C" fn(*const KfSdkError, *mut c_void);

pub type FnAbiVersion = unsafe extern "C" fn() -> c_int;
pub type FnClientCreate =
    unsafe extern "C" fn(*const KfSdkConfig, *mut KfSdkError) -> *mut KfSdkClient;
pub type FnClientDestroy = unsafe extern "C" fn(*mut KfSdkClient);
pub type FnCreateChallenger =
    unsafe extern "C" fn(*mut KfSdkClient, *const c_char, *const c_char, *mut KfSdkError) -> c_int;
pub type FnLogin = unsafe extern "C" fn(
    *mut KfSdkClient,
    *const c_char,
    *const c_char,
    *mut KfSdkSession,
    *mut KfSdkError,
) -> c_int;
#[repr(C)]
pub struct KfSdkOpenDuel {
    pub id: [c_char; 40],
    pub challenger: [c_char; 1024],
    pub opened_at: [c_char; 40],
}

pub type FnDuelList = unsafe extern "C" fn(*mut KfSdkClient, *mut *mut KfSdkOpenDuel, *mut usize, *mut KfSdkError) -> c_int;
pub type FnDuelListFree = unsafe extern "C" fn(*mut KfSdkOpenDuel);
pub type FnDuelOpen = unsafe extern "C" fn(*mut KfSdkClient, *mut KfSdkOpenDuel, *mut KfSdkError) -> c_int;
pub type FnDuelEnter = unsafe extern "C" fn(*mut KfSdkClient, *const c_char, *mut KfSdkLobbyJoin, *mut KfSdkError) -> c_int;

pub type FnLobbyJoin =
    unsafe extern "C" fn(*mut KfSdkClient, *mut KfSdkLobbyJoin, *mut KfSdkError) -> c_int;
pub type Fn4ffaJoin =
    unsafe extern "C" fn(*mut KfSdkClient, c_int, *mut KfSdkLobbyJoin, *mut KfSdkError) -> c_int;
pub type FnMatchRosterJson = unsafe extern "C" fn(
    *mut KfSdkClient,
    *const c_char,
    *mut *mut c_char,
    *mut KfSdkError,
) -> c_int;
pub type FnMatchRosterJsonFree = unsafe extern "C" fn(*mut c_char);
pub type FnLobbyStatus =
    unsafe extern "C" fn(*mut KfSdkClient, *mut KfSdkLobbyStatus, *mut KfSdkError) -> c_int;
pub type FnMatchState = unsafe extern "C" fn(
    *mut KfSdkClient,
    *const c_char,
    *mut KfSdkMatchState,
    *mut KfSdkError,
) -> c_int;
pub type FnOpenStream = unsafe extern "C" fn(
    *mut KfSdkClient,
    *const c_char,
    *mut *mut KfSdkStream,
    *mut KfSdkError,
) -> c_int;
pub type FnSendCommand =
    unsafe extern "C" fn(*mut KfSdkClient, c_int, u32, *mut KfSdkError) -> c_int;
pub type FnSendCommandAs = unsafe extern "C" fn(
    *mut KfSdkClient,
    *const c_char,
    *const c_char,
    c_int,
    u32,
    *mut KfSdkError,
) -> c_int;
pub type FnStreamNext =
    unsafe extern "C" fn(*mut KfSdkStream, c_int, *mut KfSdkFrame, *mut KfSdkError) -> c_int;
pub type FnStreamOpenCb = unsafe extern "C" fn(
    *mut KfSdkStream,
    Option<FrameCallback>,
    Option<ErrorCallback>,
    *mut c_void,
) -> c_int;
pub type FnStreamClose = unsafe extern "C" fn(*mut KfSdkStream);
pub type FnStreamDestroy = unsafe extern "C" fn(*mut KfSdkStream);
pub type FnMatchStateToJson =
    unsafe extern "C" fn(*const KfSdkMatchState, *mut c_char, usize) -> c_int;
pub type FnFrameToJson = unsafe extern "C" fn(*const KfSdkFrame, *mut c_char, usize) -> c_int;

static LIBRARY: OnceLock<Result<Library, String>> = OnceLock::new();

/// The shared library of the ABI, loaded once.
pub fn library() -> Result<&'static Library, SdkError> {
    match LIBRARY.get_or_init(load_library) {
        Ok(library) => Ok(library),
        Err(message) => Err(SdkError::new(Status::Transport, 0, message.clone())),
    }
}

fn load_library() -> Result<Library, String> {
    let name = if cfg!(target_os = "macos") {
        "libkf_sdk_c.dylib"
    } else if cfg!(target_os = "windows") {
        "kf_sdk_c.dll"
    } else {
        "libkf_sdk_c.so"
    };

    let mut candidates: Vec<PathBuf> = Vec::new();
    if let Ok(path) = std::env::var("KF_SDK_LIBRARY") {
        candidates.push(PathBuf::from(path));
    }
    candidates.push(PathBuf::from(name));
    if let Ok(executable) = std::env::current_exe() {
        if let Some(directory) = executable.parent() {
            candidates.push(directory.join(name));
        }
    }
    let manifest = Path::new(env!("CARGO_MANIFEST_DIR"));
    candidates.push(manifest.join("../../build").join(name));
    candidates.push(manifest.join("../build").join(name));

    let mut tried = Vec::new();
    for candidate in candidates {
        tried.push(candidate.display().to_string());
        // SAFETY: the library stays loaded for the lifetime of the process.
        if let Ok(library) = unsafe { Library::new(&candidate) } {
            return Ok(library);
        }
    }

    Err(format!(
        "The kf_sdk_c library was not found. Tried: {}",
        tried.join(", ")
    ))
}

/// A zeroed ABI struct. Every type here is plain data, so zeroing is valid.
pub(crate) fn zeroed<T>() -> T {
    // SAFETY: the ABI structs are POD: integers, byte arrays and arrays of POD.
    unsafe { std::mem::zeroed() }
}

/// The text as the ABI's fixed buffer: cut at the end and NUL-terminated.
pub(crate) fn to_array<const N: usize>(text: &str) -> [c_char; N] {
    let mut buffer = [0 as c_char; N];
    let bytes = text.as_bytes();
    let count = bytes.len().min(N.saturating_sub(1));
    for (index, byte) in bytes[..count].iter().enumerate() {
        buffer[index] = *byte as c_char;
    }
    buffer
}

/// The ABI's fixed buffer as text, up to the first NUL.
pub(crate) fn from_array<const N: usize>(raw: &[c_char; N]) -> String {
    let mut length = 0;
    while length < N && raw[length] != 0 {
        length += 1;
    }
    let bytes: Vec<u8> = raw[..length].iter().map(|value| *value as u8).collect();
    String::from_utf8_lossy(&bytes).into_owned()
}

/// The ABI's error as the wrapper's error.
pub(crate) fn error_from_native(error: &KfSdkError) -> SdkError {
    SdkError::new(
        Status::from_i32(error.code),
        error.http_status,
        from_array(&error.message),
    )
}

/// Fails when the ABI reported a failure.
pub(crate) fn check(status: c_int, error: &KfSdkError) -> Result<(), SdkError> {
    if status == 0 {
        Ok(())
    } else {
        Err(error_from_native(error))
    }
}
