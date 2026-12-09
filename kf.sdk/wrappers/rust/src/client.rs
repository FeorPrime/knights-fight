//! The client and the stream of the C ABI.
//!
//! Both own their handle and release it when they are dropped; the crate never
//! leaks a raw pointer to the caller.

use crate::abi_sym;
use crate::error::{SdkError, Status};
use crate::ffi;
use crate::types::{Command, Config, Frame, LobbyJoin, LobbyStatus, MatchState, Session};
use std::ffi::{CStr, CString};
use std::os::raw::{c_char, c_void};
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::ptr::null_mut;

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct OpenDuel {
    pub id: String,
    pub challenger: String,
    pub opened_at: String,
}

impl OpenDuel {
    fn from_native(native: &ffi::KfSdkOpenDuel) -> Self {
        Self { id: ffi::from_array(&native.id), challenger: ffi::from_array(&native.challenger), opened_at: ffi::from_array(&native.opened_at) }
    }
}

struct DuelEntries(*mut ffi::KfSdkOpenDuel, ffi::FnDuelListFree);

impl Drop for DuelEntries {
    fn drop(&mut self) { unsafe { (self.1)(self.0) } }
}

struct RosterJson(*mut c_char, ffi::FnMatchRosterJsonFree);

impl Drop for RosterJson {
    fn drop(&mut self) {
        unsafe { (self.1)(self.0) }
    }
}

/// The revision of the ABI this wrapper was written against.
pub fn abi_version() -> Result<i32, SdkError> {
    let library = ffi::library()?;
    let abi_version = abi_sym!(library, "kf_sdk_abi_version", ffi::FnAbiVersion);
    // SAFETY: the symbol has the ABI's signature.
    Ok(unsafe { abi_version() })
}

fn c_string(text: &str, what: &str) -> Result<CString, SdkError> {
    CString::new(text).map_err(|_| {
        SdkError::new(
            Status::Protocol,
            0,
            format!("{} contains a NUL byte.", what),
        )
    })
}

/// A client of the API. It keeps the session - the name, the bearer token and
/// the OTP seed - so the commands do not repeat the credentials.
pub struct Client {
    handle: *mut ffi::KfSdkClient,
}

impl Client {
    /// Opens a client. It touches no network, so it never fails because the
    /// server is down.
    pub fn open(config: Config) -> Result<Self, SdkError> {
        let library = ffi::library()?;
        let create = abi_sym!(library, "kf_sdk_client_create", ffi::FnClientCreate);

        let native = config.to_native();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: the pointers are valid for the call; the ABI copies what it needs.
        let handle = unsafe { create(&native, &mut error) };
        if handle.is_null() {
            return Err(ffi::error_from_native(&error));
        }
        Ok(Self { handle })
    }

    /// Registers a challenger.
    pub fn create_challenger(&self, name: &str, secret: &str) -> Result<(), SdkError> {
        let library = ffi::library()?;
        let create = abi_sym!(
            library,
            "kf_sdk_client_create_challenger",
            ffi::FnCreateChallenger
        );
        let name = c_string(name, "The challenger name")?;
        let secret = c_string(secret, "The secret")?;
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: the strings and the error outlive the call.
        let status = unsafe { create(self.handle, name.as_ptr(), secret.as_ptr(), &mut error) };
        ffi::check(status, &error)
    }

    /// Logs in and keeps the session.
    pub fn login(&self, name: &str, secret: &str) -> Result<Session, SdkError> {
        let library = ffi::library()?;
        let login = abi_sym!(library, "kf_sdk_client_login", ffi::FnLogin);
        let name = c_string(name, "The challenger name")?;
        let secret = c_string(secret, "The secret")?;
        let mut native: ffi::KfSdkSession = ffi::zeroed();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: every pointer is valid for the call.
        let status = unsafe {
            login(
                self.handle,
                name.as_ptr(),
                secret.as_ptr(),
                &mut native,
                &mut error,
            )
        };
        ffi::check(status, &error)?;
        Ok(Session::from_native(&native))
    }

    /// Marks the challenger ready and waits for an opponent - a long poll.
    pub fn lobby_join(&self) -> Result<LobbyJoin, SdkError> {
        let library = ffi::library()?;
        let join = abi_sym!(library, "kf_sdk_client_lobby_join", ffi::FnLobbyJoin);
        let mut native: ffi::KfSdkLobbyJoin = ffi::zeroed();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: every pointer is valid for the call.
        let status = unsafe { join(self.handle, &mut native, &mut error) };
        ffi::check(status, &error)?;
        Ok(LobbyJoin::from_native(&native))
    }

    /// Joins the 4FFA queue and waits for a match when `ready` is true.
    /// Pass `false` to leave the queue. Requires a logged-in session.
    pub fn join_free_for_all(&self, ready: bool) -> Result<LobbyJoin, SdkError> {
        let library = ffi::library()?;
        let join = abi_sym!(library, "kf_sdk_client_4ffa_join", ffi::Fn4ffaJoin);
        let mut native: ffi::KfSdkLobbyJoin = ffi::zeroed();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        let status = unsafe { join(self.handle, i32::from(ready), &mut native, &mut error) };
        ffi::check(status, &error)?;
        Ok(LobbyJoin::from_native(&native))
    }

    pub fn list_duels(&self) -> Result<Vec<OpenDuel>, SdkError> {
        let library = ffi::library()?;
        let list = abi_sym!(library, "kf_sdk_client_duel_list", ffi::FnDuelList);
        let free = abi_sym!(library, "kf_sdk_duel_list_free", ffi::FnDuelListFree);
        let mut entries = DuelEntries(null_mut(), free);
        let mut count = 0;
        let mut error = ffi::zeroed();
        ffi::check(unsafe { list(self.handle, &mut entries.0, &mut count, &mut error) }, &error)?;
        if count == 0 { return Ok(Vec::new()); }
        Ok(unsafe { std::slice::from_raw_parts(entries.0, count) }.iter().map(OpenDuel::from_native).collect())
    }

    pub fn open_duel(&self) -> Result<OpenDuel, SdkError> {
        let library = ffi::library()?;
        let open = abi_sym!(library, "kf_sdk_client_duel_open", ffi::FnDuelOpen);
        let mut native = ffi::zeroed();
        let mut error = ffi::zeroed();
        ffi::check(unsafe { open(self.handle, &mut native, &mut error) }, &error)?;
        Ok(OpenDuel::from_native(&native))
    }

    pub fn join_duel(&self, id: &str) -> Result<LobbyJoin, SdkError> { self.enter_duel(id, false) }
    pub fn wait_for_duel(&self, id: &str) -> Result<LobbyJoin, SdkError> { self.enter_duel(id, true) }

    fn enter_duel(&self, id: &str, wait: bool) -> Result<LobbyJoin, SdkError> {
        let library = ffi::library()?;
        let operation = if wait { abi_sym!(library, "kf_sdk_client_duel_wait", ffi::FnDuelEnter) }
            else { abi_sym!(library, "kf_sdk_client_duel_join", ffi::FnDuelEnter) };
        let id = c_string(id, "The duel id")?;
        let mut native = ffi::zeroed();
        let mut error = ffi::zeroed();
        ffi::check(unsafe { operation(self.handle, id.as_ptr(), &mut native, &mut error) }, &error)?;
        Ok(LobbyJoin::from_native(&native))
    }

    /// Reads the lobby.
    pub fn lobby_status(&self) -> Result<LobbyStatus, SdkError> {
        let library = ffi::library()?;
        let status_fn = abi_sym!(library, "kf_sdk_client_lobby_status", ffi::FnLobbyStatus);
        let mut native: ffi::KfSdkLobbyStatus = ffi::zeroed();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: every pointer is valid for the call.
        let status = unsafe { status_fn(self.handle, &mut native, &mut error) };
        ffi::check(status, &error)?;
        Ok(LobbyStatus::from_native(&native))
    }

    /// Reads the state of a match.
    pub fn match_state(&self, match_id: &str) -> Result<MatchState, SdkError> {
        let library = ffi::library()?;
        let state_fn = abi_sym!(library, "kf_sdk_client_match_state", ffi::FnMatchState);
        let match_id = c_string(match_id, "The match id")?;
        let mut native: ffi::KfSdkMatchState = ffi::zeroed();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: every pointer is valid for the call.
        let status = unsafe { state_fn(self.handle, match_id.as_ptr(), &mut native, &mut error) };
        ffi::check(status, &error)?;
        Ok(MatchState::from_native(&native))
    }

    /// Returns match state JSON with the full roster. The returned string is
    /// Rust-owned; the native buffer is released before returning.
    pub fn match_roster_json(&self, match_id: &str) -> Result<String, SdkError> {
        let match_id = c_string(match_id, "The match id")?;
        let library = ffi::library()?;
        let get = abi_sym!(library, "kf_sdk_client_match_roster_json", ffi::FnMatchRosterJson);
        let free = abi_sym!(library, "kf_sdk_match_roster_json_free", ffi::FnMatchRosterJsonFree);
        let mut json = RosterJson(null_mut(), free);
        let mut error: ffi::KfSdkError = ffi::zeroed();
        let status = unsafe { get(self.handle, match_id.as_ptr(), &mut json.0, &mut error) };
        ffi::check(status, &error)?;
        if json.0.is_null() {
            return Err(SdkError::new(Status::Protocol, 0, "The roster JSON is missing."));
        }
        unsafe { CStr::from_ptr(json.0) }
            .to_str()
            .map(str::to_owned)
            .map_err(|_| SdkError::new(Status::Protocol, 0, "The roster JSON is not valid UTF-8."))
    }

    /// Opens the event stream of a match.
    pub fn open_stream(&self, match_id: &str) -> Result<Stream, SdkError> {
        let library = ffi::library()?;
        let open = abi_sym!(library, "kf_sdk_client_open_stream", ffi::FnOpenStream);
        let match_id = c_string(match_id, "The match id")?;
        let mut handle: *mut ffi::KfSdkStream = null_mut();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: every pointer is valid for the call.
        let status = unsafe { open(self.handle, match_id.as_ptr(), &mut handle, &mut error) };
        ffi::check(status, &error)?;
        if handle.is_null() {
            return Err(SdkError::new(
                Status::Protocol,
                0,
                "The ABI returned no stream.",
            ));
        }
        Ok(Stream {
            handle,
            callback: None,
        })
    }

    /// Sends a command with the session of the client.
    pub fn send_command(&self, command: Command, seq: u32) -> Result<(), SdkError> {
        let library = ffi::library()?;
        let send = abi_sym!(library, "kf_sdk_client_send_command", ffi::FnSendCommand);
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: the pointer is valid for the call.
        let status = unsafe { send(self.handle, command.as_i32(), seq, &mut error) };
        ffi::check(status, &error)
    }

    /// Sends a command with explicit credentials.
    pub fn send_command_as(
        &self,
        name: &str,
        otp_seed_or_code: &str,
        command: Command,
        seq: u32,
    ) -> Result<(), SdkError> {
        let library = ffi::library()?;
        let send = abi_sym!(
            library,
            "kf_sdk_client_send_command_as",
            ffi::FnSendCommandAs
        );
        let name = c_string(name, "The challenger name")?;
        let seed = c_string(otp_seed_or_code, "The OTP seed or code")?;
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: every pointer is valid for the call.
        let status = unsafe {
            send(
                self.handle,
                name.as_ptr(),
                seed.as_ptr(),
                command.as_i32(),
                seq,
                &mut error,
            )
        };
        ffi::check(status, &error)
    }
}

impl Drop for Client {
    fn drop(&mut self) {
        if self.handle.is_null() {
            return;
        }
        if let Ok(library) = ffi::library() {
            if let Ok(destroy) =
                unsafe { library.get::<ffi::FnClientDestroy>(b"kf_sdk_client_destroy\0") }
            {
                // SAFETY: the handle is the one the ABI gave us and it is not used again.
                unsafe { destroy(self.handle) };
            }
        }
        self.handle = null_mut();
    }
}

struct CallbackState {
    on_frame: Box<dyn FnMut(&Frame) + Send>,
    on_error: Option<Box<dyn FnMut(&SdkError) + Send>>,
}

// SAFETY: a C callback receives this pointer on the SDK's own thread.
unsafe extern "C" fn frame_trampoline(frame: *const ffi::KfSdkFrame, user_data: *mut c_void) {
    if frame.is_null() || user_data.is_null() {
        return;
    }
    let state = &mut *(user_data as *mut CallbackState);
    let parsed = Frame::from_native(&*frame);
    let _ = catch_unwind(AssertUnwindSafe(|| (state.on_frame)(&parsed)));
}

// SAFETY: a C callback receives this pointer on the SDK's own thread.
unsafe extern "C" fn error_trampoline(error: *const ffi::KfSdkError, user_data: *mut c_void) {
    if error.is_null() || user_data.is_null() {
        return;
    }
    let state = &mut *(user_data as *mut CallbackState);
    let parsed = ffi::error_from_native(&*error);
    if let Some(on_error) = state.on_error.as_mut() {
        let _ = catch_unwind(AssertUnwindSafe(|| on_error(&parsed)));
    }
}

/// The event stream of a match.
///
/// Both ways of reading it are available: [`Stream::next`] polls, and
/// [`Stream::open_callback`] delivers the frames on the SDK's own thread.
pub struct Stream {
    handle: *mut ffi::KfSdkStream,
    callback: Option<*mut CallbackState>,
}

impl Stream {
    /// Waits for one frame. `None` means the wait expired without a frame.
    pub fn next(&self, timeout_ms: i32) -> Result<Option<Frame>, SdkError> {
        let library = ffi::library()?;
        let next = abi_sym!(library, "kf_sdk_stream_next", ffi::FnStreamNext);
        let mut native: ffi::KfSdkFrame = ffi::zeroed();
        let mut error: ffi::KfSdkError = ffi::zeroed();
        // SAFETY: every pointer is valid for the call.
        let status = unsafe { next(self.handle, timeout_ms, &mut native, &mut error) };
        ffi::check(status, &error)?;
        if native.has_frame == 0 {
            Ok(None)
        } else {
            Ok(Some(Frame::from_native(&native)))
        }
    }

    /// Registers a handler that receives every frame. It runs on the SDK's own
    /// thread, so it must not block for long.
    pub fn open_callback<F>(&mut self, on_frame: F) -> Result<(), SdkError>
    where
        F: FnMut(&Frame) + Send + 'static,
    {
        self.register(Box::new(on_frame), None)
    }

    /// The same, with the stream's errors delivered to a second handler.
    pub fn open_callback_with_error<F, E>(
        &mut self,
        on_frame: F,
        on_error: E,
    ) -> Result<(), SdkError>
    where
        F: FnMut(&Frame) + Send + 'static,
        E: FnMut(&SdkError) + Send + 'static,
    {
        self.register(Box::new(on_frame), Some(Box::new(on_error)))
    }

    fn register(
        &mut self,
        on_frame: Box<dyn FnMut(&Frame) + Send>,
        on_error: Option<Box<dyn FnMut(&SdkError) + Send>>,
    ) -> Result<(), SdkError> {
        if self.callback.is_some() {
            return Err(SdkError::new(
                Status::Protocol,
                0,
                "A callback is already registered on this stream.",
            ));
        }
        let library = ffi::library()?;
        let open_cb = abi_sym!(library, "kf_sdk_stream_open_cb", ffi::FnStreamOpenCb);
        let state = Box::into_raw(Box::new(CallbackState { on_frame, on_error }));
        // SAFETY: the state lives until the stream is destroyed; the ABI calls
        // the trampolines with the pointer it was handed.
        let status = unsafe {
            open_cb(
                self.handle,
                Some(frame_trampoline),
                Some(error_trampoline),
                state as *mut c_void,
            )
        };
        if status != 0 {
            // SAFETY: the ABI did not accept the callback, so the state is ours.
            unsafe { drop(Box::from_raw(state)) };
            return Err(SdkError::new(
                Status::Protocol,
                0,
                "The callback could not be registered.",
            ));
        }
        self.callback = Some(state);
        Ok(())
    }

    /// Stops the delivery of frames.
    pub fn close(&self) {
        if self.handle.is_null() {
            return;
        }
        if let Ok(library) = ffi::library() {
            if let Ok(close) =
                unsafe { library.get::<ffi::FnStreamClose>(b"kf_sdk_stream_close\0") }
            {
                // SAFETY: the handle is the ABI's.
                unsafe { close(self.handle) };
            }
        }
    }
}

impl Drop for Stream {
    fn drop(&mut self) {
        self.close();
        if let Ok(library) = ffi::library() {
            if let Ok(destroy) =
                unsafe { library.get::<ffi::FnStreamDestroy>(b"kf_sdk_stream_destroy\0") }
            {
                // SAFETY: the handle is the ABI's and it is not used again.
                unsafe { destroy(self.handle) };
            }
        }
        self.handle = null_mut();
        if let Some(state) = self.callback.take() {
            // SAFETY: the stream is destroyed, so the ABI no longer calls it.
            unsafe { drop(Box::from_raw(state)) };
        }
    }
}

/// The state as JSON - the escape hatch for what the structs do not carry.
pub fn match_state_to_json(state: &MatchState) -> Result<String, SdkError> {
    let library = ffi::library()?;
    let to_json = abi_sym!(
        library,
        "kf_sdk_match_state_to_json",
        ffi::FnMatchStateToJson
    );
    let native = state.to_native();
    let mut buffer = vec![0 as c_char; 16384];
    // SAFETY: the buffer and the state are valid for the call.
    let written = unsafe { to_json(&native, buffer.as_mut_ptr(), buffer.len()) };
    if written <= 0 {
        return Err(SdkError::new(
            Status::Protocol,
            0,
            "The state did not fit into the buffer.",
        ));
    }
    // SAFETY: the ABI NUL-terminated the buffer.
    Ok(unsafe { CStr::from_ptr(buffer.as_ptr()) }
        .to_string_lossy()
        .into_owned())
}

/// The frame as JSON.
pub fn frame_to_json(frame: &Frame) -> Result<String, SdkError> {
    let library = ffi::library()?;
    let to_json = abi_sym!(library, "kf_sdk_frame_to_json", ffi::FnFrameToJson);
    let native = frame.to_native();
    let mut buffer = vec![0 as c_char; 32768];
    // SAFETY: the buffer and the frame are valid for the call.
    let written = unsafe { to_json(&native, buffer.as_mut_ptr(), buffer.len()) };
    if written <= 0 {
        return Err(SdkError::new(
            Status::Protocol,
            0,
            "The frame did not fit into the buffer.",
        ));
    }
    // SAFETY: the ABI NUL-terminated the buffer.
    Ok(unsafe { CStr::from_ptr(buffer.as_ptr()) }
        .to_string_lossy()
        .into_owned())
}
