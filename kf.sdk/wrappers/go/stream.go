package kfsdk

/*
#include <stdlib.h>
#include "kf/sdk/c/kf_sdk.h"

int kfWrapStreamOpenCb(kf_sdk_stream* stream, void* user_data);
*/
import "C"

import (
	"runtime"
	"unsafe"
)

// Stream is the event stream of a match. Both ways of reading it are
// available: Next polls, and OpenCallback delivers the frames on the SDK's
// own thread.
type Stream struct {
	handle   *C.kf_sdk_stream
	callback *callbackRegistration
}

// Next waits for one frame. A nil frame means the wait expired without a
// frame; a failure returns an *SdkError.
func (s *Stream) Next(timeoutMs int) (*Frame, error) {
	if s.handle == nil {
		return nil, &SdkError{Code: StatusProtocol, Message: "The stream is destroyed."}
	}
	var native C.kf_sdk_frame
	var nativeErr C.kf_sdk_error
	if status := C.kf_sdk_stream_next(s.handle, C.int(timeoutMs), &native, &nativeErr); status != 0 {
		return nil, sdkError(&nativeErr)
	}
	if native.has_frame == 0 {
		return nil, nil
	}
	frame := frameFromC(&native)
	return &frame, nil
}

// OpenCallback registers a handler that receives every frame. It runs on the
// SDK's own thread, so it must not block for long.
func (s *Stream) OpenCallback(onFrame func(*Frame)) error {
	return s.openCallback(onFrame, nil)
}

// OpenCallbackWithError is OpenCallback with the stream's errors delivered to
// a second handler.
func (s *Stream) OpenCallbackWithError(onFrame func(*Frame), onError func(*SdkError)) error {
	return s.openCallback(onFrame, onError)
}

func (s *Stream) openCallback(onFrame func(*Frame), onError func(*SdkError)) error {
	if s.handle == nil {
		return &SdkError{Code: StatusProtocol, Message: "The stream is destroyed."}
	}
	if s.callback != nil {
		return &SdkError{Code: StatusProtocol, Message: "A callback is already registered on this stream."}
	}

	id := callbackSequence.Add(1)
	callbackRegistry.Store(id, &callbackEntry{onFrame: onFrame, onError: onError})

	memory := C.malloc(C.size_t(unsafe.Sizeof(C.uintptr_t(0))))
	if memory == nil {
		callbackRegistry.Delete(id)
		return &SdkError{Code: StatusOutOfMemory, Message: "The callback could not be allocated."}
	}
	*(*C.uintptr_t)(memory) = C.uintptr_t(id)

	if status := C.kfWrapStreamOpenCb(s.handle, memory); status != 0 {
		callbackRegistry.Delete(id)
		C.free(memory)
		return &SdkError{Code: StatusProtocol, Message: "The callback could not be registered."}
	}
	s.callback = &callbackRegistration{id: id, memory: memory}
	return nil
}

// Close stops the delivery of frames.
func (s *Stream) Close() {
	if s.handle == nil {
		return
	}
	C.kf_sdk_stream_close(s.handle)
}

// Destroy stops the stream and releases it. Calling it twice is safe.
func (s *Stream) Destroy() {
	if s.handle == nil {
		return
	}
	C.kf_sdk_stream_close(s.handle)
	C.kf_sdk_stream_destroy(s.handle)
	s.handle = nil
	runtime.SetFinalizer(s, nil)
	if s.callback != nil {
		callbackRegistry.Delete(s.callback.id)
		C.free(s.callback.memory)
		s.callback = nil
	}
}

type callbackRegistration struct {
	id     uint64
	memory unsafe.Pointer
}
