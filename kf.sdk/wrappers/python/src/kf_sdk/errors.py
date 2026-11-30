"""The error of the kf.sdk C ABI.

The message is the ABI's own message: it never carries a secret, a seed or a
JWT, so it is safe to log. The wrapper adds nothing to it.
"""

from __future__ import annotations

from enum import IntEnum


class SdkErrorCode(IntEnum):
    """The status codes of the ABI - the ``kf::ErrorCode`` of the C++ API."""

    OK = 0
    TRANSPORT = 1
    HTTP_STATUS = 2
    CRYPTO = 3
    PROTOCOL = 4
    TIMEOUT = 5
    CONFLICT = 6
    UNAUTHORISED = 7
    NOT_FOUND = 8
    OUT_OF_MEMORY = 9


class SdkError(Exception):
    """A call of the ABI failed.

    ``code`` is the machine-readable reason, ``http_status`` the status the
    server answered (0 when there was none) and ``message`` the text of the
    ABI.
    """

    def __init__(self, code: SdkErrorCode, http_status: int, message: str) -> None:
        self.code = code
        self.http_status = http_status
        self.message = message
        super().__init__(f'[{code.name}] {message}')

    def __repr__(self) -> str:
        return (
            f'SdkError(code={self.code.name}, http_status={self.http_status}, '
            f'message={self.message!r})'
        )
