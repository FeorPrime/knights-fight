// The C ABI of the kf.sdk library.
//
// A bot in any language binds this: an opaque client, an opaque stream and
// plain structs for everything else. No C++ type crosses the boundary and no
// exception does either.
//
// Every call that can fail answers with a kf_sdk_status and fills a
// kf_sdk_error: the message is safe to log - it never carries a secret, a
// seed or a JWT.

#ifndef KF_SDK_H
#define KF_SDK_H

#include "kf/sdk/c/kf_sdk_types.h"

#ifdef __cplusplus
extern "C" {
#endif

/* The revision of this ABI. A struct grows by appending, so a caller that
   was compiled against an older revision still works. */
KF_SDK_API int kf_sdk_abi_version(void);

KF_SDK_API kf_sdk_client* kf_sdk_client_create(const kf_sdk_config* config, kf_sdk_error* error);
KF_SDK_API void           kf_sdk_client_destroy(kf_sdk_client* client);

KF_SDK_API int kf_sdk_client_create_challenger(kf_sdk_client* client, const char* name,
                                               const char* secret, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_login(kf_sdk_client* client, const char* name, const char* secret,
                                   kf_sdk_session* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_lobby_join(kf_sdk_client* client, kf_sdk_lobby_join* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_4ffa_join(kf_sdk_client* client, int ready, kf_sdk_lobby_join* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_match_roster_json(kf_sdk_client* client, const char* match_id, char** out, kf_sdk_error* error);
KF_SDK_API void kf_sdk_match_roster_json_free(char* json);
typedef struct kf_sdk_open_duel {
    char id[40];
    char challenger[1024];
    char opened_at[40];
} kf_sdk_open_duel;

KF_SDK_API int kf_sdk_client_duel_list(kf_sdk_client* client, kf_sdk_open_duel** out, size_t* count, kf_sdk_error* error);
KF_SDK_API void kf_sdk_duel_list_free(kf_sdk_open_duel* duels);
KF_SDK_API int kf_sdk_client_duel_open(kf_sdk_client* client, kf_sdk_open_duel* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_duel_join(kf_sdk_client* client, const char* id, kf_sdk_lobby_join* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_duel_wait(kf_sdk_client* client, const char* id, kf_sdk_lobby_join* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_lobby_status(kf_sdk_client* client, kf_sdk_lobby_status* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_match_state(kf_sdk_client* client, const char* match_id,
                                         kf_sdk_match_state* out, kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_open_stream(kf_sdk_client* client, const char* match_id,
                                         kf_sdk_stream** out, kf_sdk_error* error);

KF_SDK_API int kf_sdk_client_send_command(kf_sdk_client* client, int command, uint32_t seq,
                                          kf_sdk_error* error);
KF_SDK_API int kf_sdk_client_send_command_as(kf_sdk_client* client, const char* name,
                                             const char* otp_seed_or_code, int command,
                                             uint32_t seq, kf_sdk_error* error);

/* The stream - both consumption styles. */
KF_SDK_API int  kf_sdk_stream_next(kf_sdk_stream* stream, int timeout_ms, kf_sdk_frame* out,
                                   kf_sdk_error* error);
KF_SDK_API int  kf_sdk_stream_open_cb(kf_sdk_stream* stream, kf_sdk_frame_callback on_frame,
                                      kf_sdk_error_callback on_error, void* user_data);
KF_SDK_API void kf_sdk_stream_close(kf_sdk_stream* stream);
KF_SDK_API void kf_sdk_stream_destroy(kf_sdk_stream* stream);

/* The JSON escape hatch - everything the structs do not carry. */
KF_SDK_API int kf_sdk_match_state_to_json(const kf_sdk_match_state* state, char* buffer,
                                          size_t buffer_size);
KF_SDK_API int kf_sdk_frame_to_json(const kf_sdk_frame* frame, char* buffer, size_t buffer_size);

#ifdef __cplusplus
}
#endif

#endif /* KF_SDK_H */
