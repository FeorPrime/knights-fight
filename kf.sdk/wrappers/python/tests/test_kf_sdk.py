"""The seven checks of the wrapper test surface.

No live server is needed: the suite only talks to a port nothing listens on.
"""

from __future__ import annotations

import ctypes
import json
import os
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))

from kf_sdk import (  # noqa: E402
    Client,
    Command,
    Config,
    Frame,
    MatchState,
    Position,
    SdkError,
    SdkErrorCode,
    abi_version,
    frame_to_json,
    match_state_to_json,
)
from kf_sdk import _ffi  # noqa: E402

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
