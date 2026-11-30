package kfsdk

/*
#include "kf/sdk/c/kf_sdk.h"
*/
import "C"

import (
	"sync"
	"sync/atomic"
	"unsafe"
)

type callbackEntry struct {
	onFrame func(*Frame)
	onError func(*SdkError)
}

var (
	callbackRegistry sync.Map
	callbackSequence atomic.Uint64
)

//export kfGoFrameCallback
func kfGoFrameCallback(frame *C.kf_sdk_frame, userData unsafe.Pointer) {
	if frame == nil || userData == nil {
		return
	}
	id := uint64(*(*C.uintptr_t)(userData))
	value, ok := callbackRegistry.Load(id)
	if !ok {
		return
	}
	entry, ok := value.(*callbackEntry)
	if !ok || entry.onFrame == nil {
		return
	}

	parsed := frameFromC(frame)
	defer func() { _ = recover() }() // never unwind into the C frame
	entry.onFrame(&parsed)
}

//export kfGoErrorCallback
func kfGoErrorCallback(native *C.kf_sdk_error, userData unsafe.Pointer) {
	if native == nil || userData == nil {
		return
	}
	id := uint64(*(*C.uintptr_t)(userData))
	value, ok := callbackRegistry.Load(id)
	if !ok {
		return
	}
	entry, ok := value.(*callbackEntry)
	if !ok || entry.onError == nil {
		return
	}

	parsed := sdkError(native)
	defer func() { _ = recover() }() // never unwind into the C frame
	entry.onError(parsed)
}
