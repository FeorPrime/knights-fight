"""The ctypes declarations of the kf.sdk C ABI.

The field order and the types in this file must match
``kf.sdk/include/kf/sdk/c/kf_sdk_types.h`` exactly: a mistake here is memory
corruption, not a wrong answer.

The library is found through ``KF_SDK_LIBRARY`` first, then through the
platform's own name, then through the SDK's build directory.
"""

from __future__ import annotations

import ctypes
import os
import platform
from ctypes import CFUNCTYPE, POINTER, Structure, c_char, c_char_p, c_int, c_void_p
from pathlib import Path

from .errors import SdkError, SdkErrorCode


class KfSdkPosition(Structure):
    _fields_ = (('x', c_int), ('y', c_int))


class KfSdkError(Structure):
    _fields_ = (
        ('code', c_int),
        ('http_status', c_int),
        ('message', c_char * 256),
    )


class KfSdkConfig(Structure):
    _fields_ = (
        ('base_url', c_char * 256),
        ('udp_host', c_char * 64),
        ('udp_port', c_int),
    )


class KfSdkSession(Structure):
    _fields_ = (
        ('name', c_char * 64),
        ('jwt', c_char * 2048),
        ('otp_seed', c_char * 64),
        ('udp_host', c_char * 64),
    )


class KfSdkFighter(Structure):
    _fields_ = (
        ('id', c_char * 64),
        ('name', c_char * 128),
        ('position', KfSdkPosition),
        ('direction', c_int),
        ('hit_points', c_int),
        ('max_hit_points', c_int),
        ('is_alive', c_int),
        ('is_shield_active', c_int),
        ('main_weapon', c_int),
        ('offhand_item', c_int),
        ('active_bonus_count', c_int),
        ('active_bonuses', (c_char * 32) * 8),
        ('buffered_moves_count', c_int),
    )


class KfSdkBonus(Structure):
    _fields_ = (
        ('id', c_char * 64),
        ('type', c_int),
        ('position', KfSdkPosition),
        ('hit_points', c_int),
        ('is_collected', c_int),
        ('is_destroyed', c_int),
    )


class KfSdkMatchState(Structure):
    _fields_ = (
        ('match_id', c_char * 64),
        ('status', c_char * 32),
        ('winner', c_char * 64),
        ('turn_number', c_int),
        ('bounds_min', KfSdkPosition),
        ('bounds_max', KfSdkPosition),
        ('fighter1', KfSdkFighter),
        ('fighter2', KfSdkFighter),
        ('bonus_count', c_int),
        ('bonuses', KfSdkBonus * 16),
    )


class KfSdkEvent(Structure):
    _fields_ = (
        ('event_type', c_char * 48),
        ('description', c_char * 256),
        ('subject_id', c_char * 64),
        ('has_position', c_int),
        ('position', KfSdkPosition),
        ('has_value', c_int),
        ('value', c_int),
    )


class KfSdkFrame(Structure):
    _fields_ = (
        ('has_frame', c_int),
        ('match_id', c_char * 64),
        ('kind', c_int),
        ('turn_number', c_int),
        ('event_count', c_int),
        ('events', KfSdkEvent * 32),
        ('state', KfSdkMatchState),
    )


class KfSdkLobbyPlayer(Structure):
    _fields_ = (
        ('name', c_char * 64),
        ('is_ready', c_int),
        ('status', c_char * 32),
        ('last_active', c_char * 32),
        ('ready_since', c_char * 32),
        ('avatar_url', c_char * 256),
        ('match_id', c_char * 64),
        ('opponent', c_char * 64),
    )


class KfSdkLobbyStatus(Structure):
    _fields_ = (
        ('waiting_count', c_int),
        ('queue_count', c_int),
        ('queue', (c_char * 64) * 8),
        ('player_count', c_int),
        ('players', KfSdkLobbyPlayer * 16),
    )


class KfSdkOpenDuel(Structure):
    _fields_ = (('id', c_char * 40), ('challenger', c_char * 1024), ('opened_at', c_char * 40))


class KfSdkLobbyJoin(Structure):
    _fields_ = (
        ('success', c_int),
        ('message', c_char * 256),
        ('match_id', c_char * 64),
        ('opponent', c_char * 64),
    )


# The callbacks the stream calls. They run on the SDK's own thread.
FRAME_CALLBACK = CFUNCTYPE(None, POINTER(KfSdkFrame), c_void_p)
ERROR_CALLBACK = CFUNCTYPE(None, POINTER(KfSdkError), c_void_p)


def _library_name() -> str:
    system = platform.system()
    if system == 'Darwin':
        return 'libkf_sdk_c.dylib'
    if system == 'Windows':
        return 'kf_sdk_c.dll'
    return 'libkf_sdk_c.so'


def _build_directory() -> Path | None:
    """The SDK's build directory, found by walking up from this file."""
    for parent in Path(__file__).resolve().parents:
        candidate = parent / 'build'
        if (candidate / _library_name()).exists():
            return candidate
    return None


def _candidates() -> list[str]:
    override = os.environ.get('KF_SDK_LIBRARY')
    candidates = []
    if override:
        candidates.append(override)
    candidates.append(_library_name())
    build = _build_directory()
    if build is not None:
        candidates.append(str(build / _library_name()))
    return candidates


def _bind(lib: ctypes.CDLL) -> None:
    """Give every function its prototype, so ctypes never guesses."""
    lib.kf_sdk_abi_version.restype = c_int
    lib.kf_sdk_abi_version.argtypes = ()

    lib.kf_sdk_client_create.restype = c_void_p
    lib.kf_sdk_client_create.argtypes = (POINTER(KfSdkConfig), POINTER(KfSdkError))

    lib.kf_sdk_client_destroy.restype = None
    lib.kf_sdk_client_destroy.argtypes = (c_void_p,)

    lib.kf_sdk_client_create_challenger.restype = c_int
    lib.kf_sdk_client_create_challenger.argtypes = (
        c_void_p, c_char_p, c_char_p, POINTER(KfSdkError),
    )

    lib.kf_sdk_client_login.restype = c_int
    lib.kf_sdk_client_login.argtypes = (
        c_void_p, c_char_p, c_char_p, POINTER(KfSdkSession), POINTER(KfSdkError),
    )

    lib.kf_sdk_client_lobby_join.restype = c_int
    lib.kf_sdk_client_lobby_join.argtypes = (c_void_p, POINTER(KfSdkLobbyJoin), POINTER(KfSdkError))

    join_4ffa = getattr(lib, 'kf_sdk_client_4ffa_join', None)
    if join_4ffa is not None:
        join_4ffa.restype = c_int
        join_4ffa.argtypes = (c_void_p, c_int, POINTER(KfSdkLobbyJoin), POINTER(KfSdkError))

    lib.kf_sdk_client_duel_list.restype = c_int
    lib.kf_sdk_client_duel_list.argtypes = (c_void_p, POINTER(POINTER(KfSdkOpenDuel)), POINTER(ctypes.c_size_t), POINTER(KfSdkError))
    lib.kf_sdk_duel_list_free.restype = None
    lib.kf_sdk_duel_list_free.argtypes = (POINTER(KfSdkOpenDuel),)
    lib.kf_sdk_client_duel_open.restype = c_int
    lib.kf_sdk_client_duel_open.argtypes = (c_void_p, POINTER(KfSdkOpenDuel), POINTER(KfSdkError))
    for operation in (lib.kf_sdk_client_duel_join, lib.kf_sdk_client_duel_wait):
        operation.restype = c_int
        operation.argtypes = (c_void_p, c_char_p, POINTER(KfSdkLobbyJoin), POINTER(KfSdkError))

    lib.kf_sdk_client_lobby_status.restype = c_int
    lib.kf_sdk_client_lobby_status.argtypes = (
        c_void_p, POINTER(KfSdkLobbyStatus), POINTER(KfSdkError),
    )

    lib.kf_sdk_client_match_state.restype = c_int
    lib.kf_sdk_client_match_state.argtypes = (
        c_void_p, c_char_p, POINTER(KfSdkMatchState), POINTER(KfSdkError),
    )

    roster_json = getattr(lib, 'kf_sdk_client_match_roster_json', None)
    roster_free = getattr(lib, 'kf_sdk_match_roster_json_free', None)
    if roster_json is not None and roster_free is not None:
        roster_json.restype = c_int
        roster_json.argtypes = (c_void_p, c_char_p, POINTER(POINTER(c_char)), POINTER(KfSdkError))
        roster_free.restype = None
        roster_free.argtypes = (POINTER(c_char),)

    lib.kf_sdk_client_open_stream.restype = c_int
    lib.kf_sdk_client_open_stream.argtypes = (c_void_p, c_char_p, POINTER(c_void_p), POINTER(KfSdkError))

    lib.kf_sdk_client_send_command.restype = c_int
    lib.kf_sdk_client_send_command.argtypes = (c_void_p, c_int, c_int, POINTER(KfSdkError))

    lib.kf_sdk_client_send_command_as.restype = c_int
    lib.kf_sdk_client_send_command_as.argtypes = (
        c_void_p, c_char_p, c_char_p, c_int, c_int, POINTER(KfSdkError),
    )

    lib.kf_sdk_stream_next.restype = c_int
    lib.kf_sdk_stream_next.argtypes = (c_void_p, c_int, POINTER(KfSdkFrame), POINTER(KfSdkError))

    lib.kf_sdk_stream_open_cb.restype = c_int
    lib.kf_sdk_stream_open_cb.argtypes = (
        c_void_p, FRAME_CALLBACK, ERROR_CALLBACK, c_void_p,
    )

    lib.kf_sdk_stream_close.restype = None
    lib.kf_sdk_stream_close.argtypes = (c_void_p,)

    lib.kf_sdk_stream_destroy.restype = None
    lib.kf_sdk_stream_destroy.argtypes = (c_void_p,)

    lib.kf_sdk_match_state_to_json.restype = c_int
    lib.kf_sdk_match_state_to_json.argtypes = (
        POINTER(KfSdkMatchState), c_char_p, ctypes.c_size_t,
    )

    lib.kf_sdk_frame_to_json.restype = c_int
    lib.kf_sdk_frame_to_json.argtypes = (POINTER(KfSdkFrame), c_char_p, ctypes.c_size_t)


_library: ctypes.CDLL | None = None


def library() -> ctypes.CDLL:
    """The loaded shared library. It is loaded once, on the first call."""
    global _library
    if _library is not None:
        return _library

    tried = []
    for candidate in _candidates():
        try:
            loaded = ctypes.CDLL(candidate)
        except OSError as exc:
            tried.append(f'{candidate}: {exc}')
            continue
        _bind(loaded)
        _library = loaded
        return _library

    raise SdkError(
        SdkErrorCode.TRANSPORT,
        0,
        'The kf.sdk library could not be loaded: ' + '; '.join(tried),
    )
