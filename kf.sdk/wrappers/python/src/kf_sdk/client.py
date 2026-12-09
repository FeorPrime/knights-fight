"""The client and the stream of the kf.sdk C ABI.

Both are thin: they call the ABI and carry its answer. The wrapper owns no
state of its own, never logs and never puts a secret into an error message.
"""

from __future__ import annotations

import ctypes
from typing import Callable, Optional

from . import _ffi
from ._ffi import (
    ERROR_CALLBACK,
    FRAME_CALLBACK,
    KfSdkError,
    KfSdkFrame,
    KfSdkLobbyJoin,
    KfSdkLobbyStatus,
    KfSdkMatchState,
    KfSdkSession,
    library,
)
from .errors import SdkError, SdkErrorCode
from .models import (
    Command,
    Config,
    Frame,
    LobbyJoin,
    LobbyStatus,
    MatchState,
    OpenDuel,
    Session,
)


def _to_error(error: KfSdkError) -> SdkError:
    """The ABI's error as the wrapper's error."""
    try:
        code = SdkErrorCode(error.code)
    except ValueError:
        code = SdkErrorCode.TRANSPORT
    message = error.message.split(b'\0', 1)[0].decode('utf-8', errors='replace')
    return SdkError(code, error.http_status, message)


def _check(status: int, error: KfSdkError) -> None:
    """Raise when the ABI reported a failure."""
    if status != 0:
        raise _to_error(error)


def abi_version() -> int:
    """The revision of the ABI this wrapper was written against."""
    return int(library().kf_sdk_abi_version())


class Client:
    """A client of the API.

    The client keeps the session - the name, the bearer token and the OTP seed
    - so the commands do not repeat the credentials.
    """

    def __init__(self, config: Config) -> None:
        self._handle: Optional[int] = None
        native = config.to_native()
        error = KfSdkError()
        handle = library().kf_sdk_client_create(
            ctypes.byref(native), ctypes.byref(error)
        )
        if not handle:
            raise _to_error(error)
        self._handle = handle

    @classmethod
    def open(cls, config: Config) -> 'Client':
        """Open a client. It touches no network, so it never fails on a dead server."""
        return cls(config)

    def close(self) -> None:
        """Release the client. Calling it twice is safe."""
        if self._handle is not None:
            library().kf_sdk_client_destroy(self._handle)
            self._handle = None

    def __enter__(self) -> 'Client':
        return self

    def __exit__(self, *_exc) -> None:
        self.close()

    def __del__(self) -> None:
        try:
            self.close()
        except Exception:
            pass

    @property
    def _client(self) -> int:
        if self._handle is None:
            raise SdkError(SdkErrorCode.PROTOCOL, 0, 'The client is closed.')
        return self._handle

    def create_challenger(self, name: str, secret: str) -> None:
        """Register a challenger."""
        error = KfSdkError()
        status = library().kf_sdk_client_create_challenger(
            self._client, name.encode('utf-8'), secret.encode('utf-8'), ctypes.byref(error)
        )
        _check(status, error)

    def login(self, name: str, secret: str) -> Session:
        """Log in and keep the session."""
        native = KfSdkSession()
        error = KfSdkError()
        status = library().kf_sdk_client_login(
            self._client,
            name.encode('utf-8'),
            secret.encode('utf-8'),
            ctypes.byref(native),
            ctypes.byref(error),
        )
        _check(status, error)
        return Session.from_native(native)

    def list_duels(self) -> list[OpenDuel]:
        lib = library()
        entries = ctypes.POINTER(_ffi.KfSdkOpenDuel)()
        count = ctypes.c_size_t()
        error = KfSdkError()
        _check(lib.kf_sdk_client_duel_list(self._client, ctypes.byref(entries), ctypes.byref(count), ctypes.byref(error)), error)
        try:
            return [OpenDuel.from_native(entries[index]) for index in range(count.value)]
        finally:
            lib.kf_sdk_duel_list_free(entries)

    def open_duel(self) -> OpenDuel:
        native = _ffi.KfSdkOpenDuel()
        error = KfSdkError()
        _check(library().kf_sdk_client_duel_open(self._client, ctypes.byref(native), ctypes.byref(error)), error)
        return OpenDuel.from_native(native)

    def join_duel(self, duel_id: str) -> LobbyJoin:
        return self._enter_duel(library().kf_sdk_client_duel_join, duel_id)

    def wait_for_duel(self, duel_id: str) -> LobbyJoin:
        return self._enter_duel(library().kf_sdk_client_duel_wait, duel_id)

    def _enter_duel(self, operation, duel_id: str) -> LobbyJoin:
        native = KfSdkLobbyJoin()
        error = KfSdkError()
        _check(operation(self._client, duel_id.encode('utf-8'), ctypes.byref(native), ctypes.byref(error)), error)
        return LobbyJoin.from_native(native)

    def lobby_join(self) -> LobbyJoin:
        """Mark the challenger ready and wait for an opponent - a long poll."""
        native = KfSdkLobbyJoin()
        error = KfSdkError()
        status = library().kf_sdk_client_lobby_join(
            self._client, ctypes.byref(native), ctypes.byref(error)
        )
        _check(status, error)
        return LobbyJoin.from_native(native)

    def join_free_for_all(self, ready: bool = True) -> LobbyJoin:
        """Join the 4FFA queue and wait for a match, or leave it with ``ready=False``."""
        handle = self._client
        join = getattr(library(), 'kf_sdk_client_4ffa_join', None)
        if join is None:
            raise SdkError(SdkErrorCode.PROTOCOL, 0, 'This kf.sdk library does not support the 4FFA queue.')
        native = KfSdkLobbyJoin()
        error = KfSdkError()
        _check(join(handle, 1 if ready else 0, ctypes.byref(native), ctypes.byref(error)), error)
        return LobbyJoin.from_native(native)

    def lobby_status(self) -> LobbyStatus:
        """Read the lobby."""
        native = KfSdkLobbyStatus()
        error = KfSdkError()
        status = library().kf_sdk_client_lobby_status(
            self._client, ctypes.byref(native), ctypes.byref(error)
        )
        _check(status, error)
        return LobbyStatus.from_native(native)

    def match_state(self, match_id: str) -> MatchState:
        """Read the state of a match."""
        native = KfSdkMatchState()
        error = KfSdkError()
        status = library().kf_sdk_client_match_state(
            self._client, match_id.encode('utf-8'), ctypes.byref(native), ctypes.byref(error)
        )
        _check(status, error)
        return MatchState.from_native(native)

    def match_roster_json(self, match_id: str) -> str:
        """Read the roster-aware match state as UTF-8 JSON text."""
        handle = self._client
        lib = library()
        fetch = getattr(lib, 'kf_sdk_client_match_roster_json', None)
        free = getattr(lib, 'kf_sdk_match_roster_json_free', None)
        if fetch is None or free is None:
            raise SdkError(SdkErrorCode.PROTOCOL, 0, 'This kf.sdk library does not support match rosters.')
        pointer = ctypes.POINTER(ctypes.c_char)()
        error = KfSdkError()
        _check(fetch(handle, match_id.encode('utf-8'), ctypes.byref(pointer), ctypes.byref(error)), error)
        try:
            return ctypes.string_at(pointer).decode('utf-8')
        finally:
            free(pointer)

    def open_stream(self, match_id: str) -> 'Stream':
        """Open the event stream of a match."""
        handle = ctypes.c_void_p()
        error = KfSdkError()
        status = library().kf_sdk_client_open_stream(
            self._client, match_id.encode('utf-8'), ctypes.byref(handle), ctypes.byref(error)
        )
        _check(status, error)
        return Stream(handle)

    def send_command(self, command: Command, seq: int = 1) -> None:
        """Send a command with the session of the client."""
        error = KfSdkError()
        status = library().kf_sdk_client_send_command(
            self._client, int(command), int(seq), ctypes.byref(error)
        )
        _check(status, error)

    def send_command_as(self, name: str, otp_seed_or_code: str,
                        command: Command, seq: int = 1) -> None:
        """Send a command with explicit credentials."""
        error = KfSdkError()
        status = library().kf_sdk_client_send_command_as(
            self._client,
            name.encode('utf-8'),
            otp_seed_or_code.encode('utf-8'),
            int(command),
            int(seq),
            ctypes.byref(error),
        )
        _check(status, error)


class Stream:
    """The event stream of a match.

    Both ways of reading it are always available: :meth:`next` polls, and
    :meth:`open_callback` delivers the frames on the SDK's own thread.
    """

    def __init__(self, handle: ctypes.c_void_p) -> None:
        self._handle = handle
        self._frame_callback = None
        self._error_callback = None

    def next(self, timeout_ms: int = 1000) -> Optional[Frame]:
        """Wait for one frame.

        ``None`` means the wait expired without a frame; a failure raises.
        """
        native = KfSdkFrame()
        error = KfSdkError()
        status = library().kf_sdk_stream_next(
            self._handle, int(timeout_ms), ctypes.byref(native), ctypes.byref(error)
        )
        _check(status, error)
        if not native.has_frame:
            return None
        return Frame.from_native(native)

    def open_callback(self, on_frame: Callable[[Frame], None],
                      on_error: Optional[Callable[[SdkError], None]] = None) -> None:
        """Deliver the frames through a callback.

        The callback runs on the SDK's own thread, so it must not block.
        """
        def frame_bridge(frame_pointer, _user_data):
            try:
                on_frame(Frame.from_native(frame_pointer.contents))
            except Exception:
                # An exception must never unwind into the C frame.
                pass

        def error_bridge(error_pointer, _user_data):
            if on_error is None:
                return
            try:
                on_error(_to_error(error_pointer.contents))
            except Exception:
                pass

        self._frame_callback = FRAME_CALLBACK(frame_bridge)
        self._error_callback = ERROR_CALLBACK(error_bridge)
        status = library().kf_sdk_stream_open_cb(
            self._handle, self._frame_callback, self._error_callback, None
        )
        if status != 0:
            raise SdkError(SdkErrorCode.PROTOCOL, 0, 'The callback could not be registered.')

    def close(self) -> None:
        """Stop the delivery of frames."""
        if self._handle is not None:
            library().kf_sdk_stream_close(self._handle)

    def destroy(self) -> None:
        """Release the stream."""
        if self._handle is not None:
            library().kf_sdk_stream_destroy(self._handle)
            self._handle = None

    def __enter__(self) -> 'Stream':
        return self

    def __exit__(self, *_exc) -> None:
        self.destroy()

    def __del__(self) -> None:
        try:
            self.destroy()
        except Exception:
            pass


def match_state_to_json(state: MatchState) -> str:
    """The state as JSON - the escape hatch for what the structs do not carry."""
    native = state.to_native()
    buffer = ctypes.create_string_buffer(4096)
    written = library().kf_sdk_match_state_to_json(
        ctypes.byref(native), buffer, len(buffer)
    )
    if written <= 0:
        raise SdkError(SdkErrorCode.PROTOCOL, 0, 'The state did not fit into the buffer.')
    return buffer.value.decode('utf-8')


def frame_to_json(frame: Frame) -> str:
    """The frame as JSON."""
    native = frame.to_native()
    buffer = ctypes.create_string_buffer(4096)
    written = library().kf_sdk_frame_to_json(
        ctypes.byref(native), buffer, len(buffer)
    )
    if written <= 0:
        raise SdkError(SdkErrorCode.PROTOCOL, 0, 'The frame did not fit into the buffer.')
    return buffer.value.decode('utf-8')
