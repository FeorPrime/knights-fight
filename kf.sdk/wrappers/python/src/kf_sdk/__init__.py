"""The Python wrapper of the kf.sdk C ABI.

One implementation of the protocol, shared by every bot: the wrapper calls
the ABI and carries its answer, and knows nothing about the wire format.

    from kf_sdk import Client, Config

    with Client.open(Config(base_url='http://localhost:5000/api')) as client:
        client.login('my-bot', 'my-secret')
        joined = client.lobby_join()
        state = client.match_state(joined.match_id)
"""

from .client import (
    Client,
    Stream,
    abi_version,
    frame_to_json,
    match_state_to_json,
)
from .errors import SdkError, SdkErrorCode
from .models import (
    Bonus,
    BonusType,
    Command,
    Config,
    Direction,
    Event,
    Fighter,
    Frame,
    LobbyJoin,
    OpenDuel,
    LobbyPlayer,
    LobbyStatus,
    MainWeapon,
    MatchState,
    OffhandItem,
    Position,
    Session,
)

__all__ = [
    'Bonus',
    'BonusType',
    'Client',
    'Command',
    'Config',
    'Direction',
    'Event',
    'Fighter',
    'Frame',
    'LobbyJoin',
    'OpenDuel',
    'LobbyPlayer',
    'LobbyStatus',
    'MainWeapon',
    'MatchState',
    'OffhandItem',
    'Position',
    'SdkError',
    'SdkErrorCode',
    'Session',
    'Stream',
    'abi_version',
    'frame_to_json',
    'match_state_to_json',
]
