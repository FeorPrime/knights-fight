// Package kfsdk binds the KnightFight game protocol through the kf_sdk C ABI.
//
// The package is a marshalling layer: it holds the ABI's structs, calls the
// kf_sdk_* symbols and carries the answer into Go's own types. It never
// re-implements the protocol, never prints and never puts a secret into an
// error message.
//
// The library is linked from the SDK's build directory:
//
//	CGO_LDFLAGS="-L/path/to/kf.sdk/build -lkf_sdk_c" go test ./...
//
// points the link at another build; KF_SDK_LIBRARY is not needed because cgo
// links the library at build time.
package kfsdk

/*
#cgo CFLAGS: -I${SRCDIR}/../../include
#cgo LDFLAGS: -L${SRCDIR}/../../build -lkf_sdk_c
#cgo darwin LDFLAGS: -Wl,-rpath,${SRCDIR}/../../build
#cgo linux LDFLAGS: -Wl,-rpath,${SRCDIR}/../../build

#include "kf/sdk/c/kf_sdk.h"

extern void kfGoFrameCallback(kf_sdk_frame* frame, void* user_data);
extern void kfGoErrorCallback(kf_sdk_error* error, void* user_data);

static void kfWrapBridgeFrame(const kf_sdk_frame* frame, void* user_data) {
    kfGoFrameCallback((kf_sdk_frame*)frame, user_data);
}

static void kfWrapBridgeError(const kf_sdk_error* error, void* user_data) {
    kfGoErrorCallback((kf_sdk_error*)error, user_data);
}

int kfWrapStreamOpenCb(kf_sdk_stream* stream, void* user_data) {
    return kf_sdk_stream_open_cb(stream, kfWrapBridgeFrame, kfWrapBridgeError, user_data);
}
*/
import "C"

// AbiVersion is the revision of the ABI this wrapper was written against.
func AbiVersion() int {
	return int(C.kf_sdk_abi_version())
}
