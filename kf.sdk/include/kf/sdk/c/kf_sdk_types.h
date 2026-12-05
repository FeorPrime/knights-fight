// The types of the C ABI.
//
// Every string is a fixed buffer and every struct has a fixed layout, so a
// bot in any language can hold them without a marshalling layer. A struct
// only ever grows by appending; kf_sdk_abi_version() tells a caller which
// revision it compiled against.

#ifndef KF_SDK_TYPES_H
#define KF_SDK_TYPES_H

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#  if defined(KF_SDK_BUILDING_SHARED)
#    define KF_SDK_API __declspec(dllexport)
#  elif defined(KF_SDK_USING_SHARED)
#    define KF_SDK_API __declspec(dllimport)
#  else
#    define KF_SDK_API
#  endif
#else
#  define KF_SDK_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

/* The opaque handles. A caller only ever holds a pointer to them. */
typedef struct kf_sdk_client kf_sdk_client;
typedef struct kf_sdk_stream kf_sdk_stream;

typedef enum {
    KF_SDK_OK = 0,
    KF_SDK_ERR_TRANSPORT,
    KF_SDK_ERR_HTTP_STATUS,
    KF_SDK_ERR_CRYPTO,
    KF_SDK_ERR_PROTOCOL,
    KF_SDK_ERR_TIMEOUT,
    KF_SDK_ERR_CONFLICT,
    KF_SDK_ERR_UNAUTHORISED,
    KF_SDK_ERR_NOT_FOUND,
    KF_SDK_ERR_OUT_OF_MEMORY,
} kf_sdk_status;

typedef struct {
    kf_sdk_status code;
    int          http_status;      /* the server's status, when there was one */
    char         message[256];     /* human-readable; never contains a secret */
} kf_sdk_error;

typedef struct {
    char base_url[256];
    char udp_host[64];
    int  udp_port;
} kf_sdk_config;

typedef struct {
    char name[64];
    char jwt[2048];
    char otp_seed[64];
    char udp_host[64];
} kf_sdk_session;

typedef struct { int x; int y; } kf_sdk_position;

typedef enum { KF_SDK_DIR_NORTH = 0, KF_SDK_DIR_EAST, KF_SDK_DIR_SOUTH, KF_SDK_DIR_WEST } kf_sdk_direction;
typedef enum { KF_SDK_WEAPON_SWORD = 0, KF_SDK_WEAPON_SPEAR, KF_SDK_WEAPON_BOW } kf_sdk_main_weapon;
typedef enum {
    KF_SDK_OFFHAND_SHIELD = 0, KF_SDK_OFFHAND_HAMMER, KF_SDK_OFFHAND_GRAPPLING_HOOK
} kf_sdk_offhand_item;
typedef enum {
    KF_SDK_BONUS_HEART = 0, KF_SDK_BONUS_HORSE, KF_SDK_BONUS_REVERSE, KF_SDK_BONUS_RING,
    KF_SDK_BONUS_TP, KF_SDK_BONUS_BOLT, KF_SDK_BONUS_STORM
} kf_sdk_bonus_type;
typedef enum {
    KF_SDK_CMD_MOVE = 0, KF_SDK_CMD_TURN_LEFT, KF_SDK_CMD_TURN_RIGHT,
    KF_SDK_CMD_HIT_MAIN, KF_SDK_CMD_HIT_OFF
} kf_sdk_command;

typedef struct {
    char        id[64];
    char        name[128];
    kf_sdk_position position;
    int         direction;         /* a kf_sdk_direction value */
    int         hit_points;
    int         max_hit_points;
    int         is_alive;
    int         is_shield_active;
    int         main_weapon;       /* a kf_sdk_main_weapon value */
    int         offhand_item;      /* a kf_sdk_offhand_item value */
    int         active_bonus_count;
    char        active_bonuses[8][32];
    int         buffered_moves_count;
} kf_sdk_fighter;

typedef struct {
    char            id[64];
    int             type;          /* a kf_sdk_bonus_type value */
    kf_sdk_position position;
    int             hit_points;
    int             is_collected;
    int             is_destroyed;
} kf_sdk_bonus;

typedef struct {
    char            match_id[64];
    char            status[32];
    char            winner[64];
    int             turn_number;
    kf_sdk_position bounds_min;
    kf_sdk_position bounds_max;
    kf_sdk_fighter  fighter1;
    kf_sdk_fighter  fighter2;
    int             bonus_count;
    kf_sdk_bonus    bonuses[16];
} kf_sdk_match_state;

typedef struct {
    char            event_type[48];
    char            description[256];
    char            subject_id[64];
    int             has_position;
    kf_sdk_position position;
    int             has_value;
    int             value;
} kf_sdk_event;

typedef struct {
    int                 has_frame;   /* 0 when the wait expired without a frame */
    char                match_id[64];
    int                 kind;        /* 0 = the current state, 1 = a resolved turn */
    int                 turn_number;
    int                 event_count;
    kf_sdk_event        events[32];
    kf_sdk_match_state  state;
} kf_sdk_frame;

typedef struct {
    char name[64];
    int  is_ready;
    char status[32];
    char last_active[32];
    char ready_since[32];
    char avatar_url[256];
    char match_id[64];
    char opponent[64];
} kf_sdk_lobby_player;

typedef struct {
    int  waiting_count;
    int  queue_count;
    char queue[8][64];
    int  player_count;
    kf_sdk_lobby_player players[16];
} kf_sdk_lobby_status;

typedef struct {
    int  success;
    char message[256];
    char match_id[64];
    char opponent[64];
} kf_sdk_lobby_join;

typedef void (*kf_sdk_frame_callback)(const kf_sdk_frame* frame, void* user_data);
typedef void (*kf_sdk_error_callback)(const kf_sdk_error* error, void* user_data);

#ifdef __cplusplus
}
#endif

#endif /* KF_SDK_TYPES_H */
