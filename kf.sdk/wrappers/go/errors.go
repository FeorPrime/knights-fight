package kfsdk

/*
#include "kf/sdk/c/kf_sdk.h"
*/
import "C"

import "fmt"

// Status is why a call failed - the ABI's kf_sdk_status.
type Status int32

const (
	StatusOK Status = iota
	StatusTransport
	StatusHTTPStatus
	StatusCrypto
	StatusProtocol
	StatusTimeout
	StatusConflict
	StatusUnauthorised
	StatusNotFound
	StatusOutOfMemory
)

func (s Status) String() string {
	switch s {
	case StatusOK:
		return "Ok"
	case StatusTransport:
		return "Transport"
	case StatusHTTPStatus:
		return "HttpStatus"
	case StatusCrypto:
		return "Crypto"
	case StatusProtocol:
		return "Protocol"
	case StatusTimeout:
		return "Timeout"
	case StatusConflict:
		return "Conflict"
	case StatusUnauthorised:
		return "Unauthorised"
	case StatusNotFound:
		return "NotFound"
	case StatusOutOfMemory:
		return "OutOfMemory"
	default:
		return "Unknown"
	}
}

// SdkError is what a failed call returns. The message is the ABI's own: it
// never carries a secret, a seed or a JWT.
type SdkError struct {
	Code       Status
	HTTPStatus int
	Message    string
}

func (e *SdkError) Error() string {
	return fmt.Sprintf("%s (code %s, HTTP %d)", e.Message, e.Code, e.HTTPStatus)
}

func statusFromC(value C.kf_sdk_status) Status {
	code := int32(value)
	if code < 0 || code > int32(StatusOutOfMemory) {
		// A number the wrapper does not know maps to Transport, the same
		// fallback the Python wrapper uses.
		return StatusTransport
	}
	return Status(code)
}

func sdkError(err *C.kf_sdk_error) *SdkError {
	if err == nil {
		return &SdkError{Code: StatusProtocol, Message: "The ABI reported no error."}
	}
	return &SdkError{
		Code:       statusFromC(err.code),
		HTTPStatus: int(err.http_status),
		Message:    C.GoString(&err.message[0]),
	}
}

func check(status C.int, err *C.kf_sdk_error) error {
	if status == 0 {
		return nil
	}
	return sdkError(err)
}
