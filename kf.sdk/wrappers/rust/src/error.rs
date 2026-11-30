//! The error vocabulary of the ABI.

/// Why a call failed - the ABI's `kf_sdk_status`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Status {
    Ok,
    Transport,
    HttpStatus,
    Crypto,
    Protocol,
    Timeout,
    Conflict,
    Unauthorised,
    NotFound,
    OutOfMemory,
}

impl Status {
    /// The ABI's number as the wrapper's status. A number the wrapper does not
    /// know maps to `Transport`, the same fallback the Python wrapper uses.
    pub fn from_i32(value: i32) -> Self {
        match value {
            0 => Status::Ok,
            1 => Status::Transport,
            2 => Status::HttpStatus,
            3 => Status::Crypto,
            4 => Status::Protocol,
            5 => Status::Timeout,
            6 => Status::Conflict,
            7 => Status::Unauthorised,
            8 => Status::NotFound,
            9 => Status::OutOfMemory,
            _ => Status::Transport,
        }
    }

    pub fn as_i32(self) -> i32 {
        match self {
            Status::Ok => 0,
            Status::Transport => 1,
            Status::HttpStatus => 2,
            Status::Crypto => 3,
            Status::Protocol => 4,
            Status::Timeout => 5,
            Status::Conflict => 6,
            Status::Unauthorised => 7,
            Status::NotFound => 8,
            Status::OutOfMemory => 9,
        }
    }

    pub fn name(self) -> &'static str {
        match self {
            Status::Ok => "Ok",
            Status::Transport => "Transport",
            Status::HttpStatus => "HttpStatus",
            Status::Crypto => "Crypto",
            Status::Protocol => "Protocol",
            Status::Timeout => "Timeout",
            Status::Conflict => "Conflict",
            Status::Unauthorised => "Unauthorised",
            Status::NotFound => "NotFound",
            Status::OutOfMemory => "OutOfMemory",
        }
    }
}

/// What went wrong. The message is the ABI's own: it never carries a secret,
/// a seed or a JWT.
#[derive(Debug, Clone, thiserror::Error)]
#[error("{message} (code {code:?}, HTTP {http_status})")]
pub struct SdkError {
    pub code: Status,
    pub http_status: i32,
    pub message: String,
}

impl SdkError {
    pub fn new(code: Status, http_status: i32, message: impl Into<String>) -> Self {
        Self {
            code,
            http_status,
            message: message.into(),
        }
    }
}
