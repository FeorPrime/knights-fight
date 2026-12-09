"""SDK wrapper checks against the native ABI without a live game server."""

from __future__ import annotations

import ctypes
import json
import os
import sys
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from threading import Thread

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))

from kf_sdk import (  # noqa: E402
    Client,
    Command,
    Config,
    Frame,
    LobbyJoin,
    MatchState,
    Position,
    SdkError,
    SdkErrorCode,
    abi_version,
    frame_to_json,
    match_state_to_json,
)
from kf_sdk import _ffi  # noqa: E402


@pytest.mark.parametrize(('args', 'expected_ready'), [((), 1), ((False,), 0)])
def test_4ffa_join_forwards_ready_and_returns_lobby_join(monkeypatch, args, expected_ready):
    lib = _ffi.library()

    def join(handle, ready, out, error):
        assert ready == expected_ready
        result = ctypes.cast(out, ctypes.POINTER(_ffi.KfSdkLobbyJoin)).contents
        result.success = 1
        result.message = b'Queued' if ready else b'Unqueued'
        result.match_id = b'match-4' if ready else b''
        return 0

    monkeypatch.setattr(lib, 'kf_sdk_client_4ffa_join', join)
    with Client.open(_closed_port_config()) as client:
        expected = LobbyJoin(True, 'Queued', 'match-4') if expected_ready else LobbyJoin(True, 'Unqueued')
        assert client.join_free_for_all(*args) == expected


def test_4ffa_join_requires_a_session():
    with Client.open(_closed_port_config()) as client:
        with pytest.raises(SdkError) as failure:
            client.join_free_for_all()
        assert failure.value.code == SdkErrorCode.UNAUTHORISED


@pytest.mark.parametrize('valid_utf8', [True, False])
def test_match_roster_json_frees_native_buffer(monkeypatch, valid_utf8):
    roster = '{"matchId":"match-4","fighters":["A","B","C","Dé"]}'
    body = roster.encode('utf-8') if valid_utf8 else b'\xff'
    paths = []

    class Handler(BaseHTTPRequestHandler):
        def do_GET(self):
            paths.append(self.path)
            self.send_response(200)
            self.end_headers()
            self.wfile.write(body)

    lib = _ffi.library()
    native_free = lib.kf_sdk_match_roster_json_free
    freed = []

    def track_free(pointer):
        freed.append(ctypes.string_at(pointer))
        native_free(pointer)

    monkeypatch.setattr(lib, 'kf_sdk_match_roster_json_free', track_free)
    with HTTPServer(('127.0.0.1', 0), Handler) as server:
        thread = Thread(target=server.serve_forever, kwargs={'poll_interval': 0.01})
        thread.start()
        try:
            with Client.open(Config(base_url=f'http://127.0.0.1:{server.server_port}/api')) as client:
                if valid_utf8:
                    assert client.match_roster_json('match-4') == roster
                else:
                    with pytest.raises(UnicodeDecodeError):
                        client.match_roster_json('match-4')
        finally:
            server.shutdown()
            thread.join()

    assert paths == ['/api/match/match-4/state?roster=1']
    assert freed == [body]


def test_older_library_can_still_bind_and_use_legacy_calls(monkeypatch):
    native = _ffi.library()

    class LegacyLibrary:
        def __getattr__(self, name):
            if name in {'kf_sdk_client_4ffa_join', 'kf_sdk_client_match_roster_json', 'kf_sdk_match_roster_json_free'}:
                raise AttributeError(name)
            return getattr(native, name)

    legacy = LegacyLibrary()
    _ffi._bind(legacy)
    monkeypatch.setattr(_ffi, '_library', legacy)
    with Client.open(_closed_port_config()) as client:
        with pytest.raises(SdkError) as failure:
            client.lobby_join()
        assert failure.value.code == SdkErrorCode.UNAUTHORISED
        with pytest.raises(SdkError) as failure:
            client.join_free_for_all()
        assert failure.value.code == SdkErrorCode.PROTOCOL
        with pytest.raises(SdkError) as failure:
            client.match_roster_json('match-4')
        assert failure.value.code == SdkErrorCode.PROTOCOL

# The layout of the C header, as the C compiler reports it. A change of the
# header has to change these numbers, and then this test fails.
MATCH_STATE_SIZE = 2576
FRAME_SIZE = 15072
MATCH_STATE_OFFSETS = {
    'match_id': 0,
    'status': 64,
    'winner': 96,
    'turn_number': 160,
    'bounds_min': 164,
    'fighter1': 180,
    'fighter2': 672,
    'bonus_count': 1164,
    'bonuses': 1168,
}
FRAME_OFFSETS = {
    'has_frame': 0,
    'match_id': 4,
    'kind': 68,
    'turn_number': 72,
    'event_count': 76,
    'events': 80,
    'state': 12496,
}


def _closed_port_config() -> Config:
    """A config pointing at a port nothing listens on."""
    return Config(base_url='http://127.0.0.1:1/api', udp_host='127.0.0.1', udp_port=5050)


def test_the_abi_version_is_at_least_one():
    assert abi_version() >= 1


def test_a_client_opens_and_closes():
    client = Client.open(_closed_port_config())
    assert client is not None
    client.close()
    client.close()   # closing twice is safe


def test_a_transport_failure_is_a_transport_failure():
    client = Client.open(_closed_port_config())
    try:
        with pytest.raises(SdkError) as failure:
            client.login('bot', 'secret')
        assert failure.value.code == SdkErrorCode.TRANSPORT
        assert failure.value.message
    finally:
        client.close()


def test_the_struct_layout_matches_the_abi():
    assert ctypes.sizeof(_ffi.KfSdkMatchState) == MATCH_STATE_SIZE
    assert ctypes.sizeof(_ffi.KfSdkFrame) == FRAME_SIZE

    for name, offset in MATCH_STATE_OFFSETS.items():
        field = getattr(_ffi.KfSdkMatchState, name)
        assert field.offset == offset, name

    for name, offset in FRAME_OFFSETS.items():
        field = getattr(_ffi.KfSdkFrame, name)
        assert field.offset == offset, name


def test_the_json_escape_hatch_round_trips():
    state = MatchState(
        match_id='match-7',
        status='InProgress',
        winner='None',
        turn_number=12,
        bounds_min=Position(0, 0),
        bounds_max=Position(19, 19),
    )

    payload = json.loads(match_state_to_json(state))
    assert payload['matchId'] == 'match-7'
    assert payload['status'] == 'InProgress'
    assert payload['winner'] == 'None'
    assert payload['turnNumber'] == 12
    assert payload['boundsMin'] == {'x': 0, 'y': 0}
    assert payload['boundsMax'] == {'x': 19, 'y': 19}

    frame = Frame(match_id='match-7', kind=1, turn_number=12)
    payload = json.loads(frame_to_json(frame))
    assert payload['matchId'] == 'match-7'
    assert payload['kind'] == 'turn'
    assert payload['turnNumber'] == 12


def test_the_command_enum_matches():
    assert Command.MOVE == 0
    assert Command.TURN_LEFT == 1
    assert Command.TURN_RIGHT == 2
    assert Command.HIT_MAIN == 3
    assert Command.HIT_OFF == 4
    assert [command.name for command in Command] == [
        'MOVE', 'TURN_LEFT', 'TURN_RIGHT', 'HIT_MAIN', 'HIT_OFF',
    ]


def test_the_error_mapping_is_complete():
    expected = [
        'OK', 'TRANSPORT', 'HTTP_STATUS', 'CRYPTO', 'PROTOCOL',
        'TIMEOUT', 'CONFLICT', 'UNAUTHORISED', 'NOT_FOUND', 'OUT_OF_MEMORY',
    ]
    assert [code.name for code in SdkErrorCode] == expected
    assert len(SdkErrorCode) == 10
