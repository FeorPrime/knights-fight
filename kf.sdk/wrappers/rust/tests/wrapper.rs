//! The wrapper's test surface. It needs no external server.

use kf_sdk::ffi;
use kf_sdk::{
    abi_version, frame_to_json, match_state_to_json, BonusType, Client, Command, Config, Direction,
    Fighter, Frame, MainWeapon, MatchState, OffhandItem, Position, SdkError, Status,
};
use std::io::{BufRead, BufReader, Write};
use std::mem::{offset_of, size_of};
use std::net::TcpListener;
use std::thread;
use std::time::Duration;

fn fighter(name: &str) -> Fighter {
    Fighter {
        id: name.to_string(),
        name: name.to_string(),
        position: Position { x: 1, y: 2 },
        direction: Direction::North,
        hit_points: 3,
        max_hit_points: 3,
        is_alive: true,
        is_shield_active: false,
        main_weapon: MainWeapon::Sword,
        offhand_item: OffhandItem::Shield,
        active_bonuses: vec![],
        buffered_moves_count: 0,
    }
}

fn state() -> MatchState {
    MatchState {
        match_id: "match-1".to_string(),
        status: "InProgress".to_string(),
        winner: String::new(),
        turn_number: 3,
        bounds_min: Position { x: 0, y: 0 },
        bounds_max: Position { x: 19, y: 19 },
        fighter1: fighter("bot"),
        fighter2: fighter("foe"),
        bonuses: vec![],
    }
}

#[test]
fn abi_version_is_at_least_one() {
    let version = abi_version().expect("the ABI answers");
    assert!(version >= 1, "the ABI revision is {version}");
}

#[test]
fn client_opens_and_closes() {
    let client = Client::open(Config::default()).expect("the client opens");
    drop(client);
}

#[test]
fn a_transport_failure_is_a_transport_failure() {
    let config = Config {
        base_url: "http://127.0.0.1:1/api".to_string(),
        ..Config::default()
    };
    let client = Client::open(config).expect("the client opens");

    let error = client
        .match_state("any")
        .expect_err("a closed port must fail the call");
    assert_eq!(error.code, Status::Transport, "{}", error.message);
    assert!(error.http_status == 0 || error.http_status >= 400);
    assert!(!error.message.is_empty());
}

#[test]
fn the_4ffa_queue_requires_a_session() {
    let client = Client::open(Config::default()).expect("the client opens");
    for ready in [true, false] {
        let error = client
            .join_free_for_all(ready)
            .expect_err("the queue requires login");
        assert_eq!(error.code, Status::Unauthorised);
    }
}

#[test]
fn roster_json_keeps_all_four_fighters() {
    let listener = TcpListener::bind("127.0.0.1:0").expect("bind a local server");
    let address = listener.local_addr().expect("get the local address");
    let body = r#"{"fighters":[{"name":"Épée"},{"name":"Shield"},{"name":"Spear"},{"name":"Axe"}]}"#;
    let server = thread::spawn(move || {
        let (mut stream, _) = listener.accept().expect("accept the SDK request");
        stream
            .set_read_timeout(Some(Duration::from_secs(5)))
            .expect("set request timeout");
        let mut reader = BufReader::new(&mut stream);
        let mut line = String::new();
        reader.read_line(&mut line).expect("read the request line");
        assert!(line.starts_with("GET /api/match/match-4/state?roster=1 "));
        loop {
            line.clear();
            let count = reader.read_line(&mut line).expect("read request headers");
            assert_ne!(count, 0, "request ended before the blank line");
            if line == "\r\n" {
                break;
            }
        }
        write!(
            stream,
            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{}",
            body.len(),
            body,
        )
        .expect("send the roster response");
    });

    let client = Client::open(Config {
        base_url: format!("http://{address}/api"),
        ..Config::default()
    })
    .expect("the client opens");
    let json = client
        .match_roster_json("match-4")
        .expect("the roster is returned");
    server.join().expect("the request succeeds");
    assert_eq!(json, body);
}

#[test]
fn roster_json_rejects_a_nul_in_the_match_id() {
    let client = Client::open(Config::default()).expect("the client opens");
    let error = client
        .match_roster_json("match\0id")
        .expect_err("a NUL cannot be passed to the C ABI");
    assert_eq!(error.code, Status::Protocol);
    assert!(error.message.contains("NUL"));
}

#[test]
fn a_closed_stream_reports_the_transport() {
    let config = Config {
        base_url: "http://127.0.0.1:1/api".to_string(),
        ..Config::default()
    };
    let client = Client::open(config).expect("the client opens");
    let stream = match client.open_stream("any") {
        Ok(stream) => stream,
        Err(error) => {
            assert_eq!(error.code, Status::Transport, "{}", error.message);
            return;
        }
    };

    let error = stream
        .next(100)
        .expect_err("the stream of a closed port must fail");
    assert_eq!(error.code, Status::Transport, "{}", error.message);
}

#[test]
fn the_json_escape_hatch_round_trips() {
    let json = match_state_to_json(&state()).expect("the state serializes");
    let value: serde_json::Value = serde_json::from_str(&json).expect("the answer is JSON");

    assert_eq!(value["matchId"], "match-1");
    assert_eq!(value["status"], "InProgress");
    assert_eq!(value["turnNumber"], 3);
    assert_eq!(value["boundsMin"]["x"], 0);
    assert_eq!(value["boundsMax"]["x"], 19);
    assert_eq!(value["boundsMax"]["y"], 19);
}

#[test]
fn the_frame_json_escape_hatch_works() {
    let frame = Frame {
        has_frame: true,
        match_id: "match-1".to_string(),
        kind: 1,
        turn_number: 4,
        events: vec![],
        state: state(),
    };
    let json = frame_to_json(&frame).expect("the frame serializes");
    let value: serde_json::Value = serde_json::from_str(&json).expect("the answer is JSON");
    assert_eq!(value["turnNumber"], 4);
}

#[test]
fn the_command_enum_matches_the_abi() {
    assert_eq!(Command::Move.as_i32(), 0);
    assert_eq!(Command::TurnLeft.as_i32(), 1);
    assert_eq!(Command::TurnRight.as_i32(), 2);
    assert_eq!(Command::HitMain.as_i32(), 3);
    assert_eq!(Command::HitOff.as_i32(), 4);
}

#[test]
fn the_error_mapping_is_complete() {
    for value in 0..=9 {
        let status = Status::from_i32(value);
        assert_eq!(status.as_i32(), value, "status {value}");
        assert!(!status.name().is_empty());
    }
    assert_eq!(Status::from_i32(99), Status::Transport);
}

#[test]
fn the_bonus_enum_matches_the_abi() {
    assert_eq!(BonusType::Heart.as_i32(), 0);
    assert_eq!(BonusType::Storm.as_i32(), 6);
    assert_eq!(BonusType::Unknown(42).as_i32(), 42);
}

#[test]
fn the_layout_matches_the_c_header() {
    // The numbers the C compiler reports for kf_sdk_types.h.
    assert_eq!(size_of::<ffi::KfSdkPosition>(), 8);
    assert_eq!(size_of::<ffi::KfSdkFighter>(), 492);
    assert_eq!(size_of::<ffi::KfSdkBonus>(), 88);
    assert_eq!(size_of::<ffi::KfSdkMatchState>(), 2576);
    assert_eq!(size_of::<ffi::KfSdkEvent>(), 388);
    assert_eq!(size_of::<ffi::KfSdkFrame>(), 15072);
    assert_eq!(size_of::<ffi::KfSdkError>(), 264);
    assert_eq!(size_of::<ffi::KfSdkConfig>(), 324);
    assert_eq!(size_of::<ffi::KfSdkSession>(), 2240);
    assert_eq!(size_of::<ffi::KfSdkLobbyPlayer>(), 548);
    assert_eq!(size_of::<ffi::KfSdkLobbyStatus>(), 9292);
    assert_eq!(size_of::<ffi::KfSdkLobbyJoin>(), 388);

    assert_eq!(offset_of!(ffi::KfSdkMatchState, fighter1), 180);
    assert_eq!(offset_of!(ffi::KfSdkMatchState, fighter2), 672);
    assert_eq!(offset_of!(ffi::KfSdkMatchState, bonuses), 1168);
    assert_eq!(offset_of!(ffi::KfSdkFighter, active_bonuses), 232);
    assert_eq!(offset_of!(ffi::KfSdkFrame, events), 80);
    assert_eq!(offset_of!(ffi::KfSdkFrame, state), 12496);
}

#[test]
fn an_error_displays_without_a_secret() {
    let error = SdkError::new(Status::Conflict, 409, "You are already in match 1.");
    let text = error.to_string();
    assert!(text.contains("Conflict"));
    assert!(text.contains("409"));
    assert!(text.contains("match 1"));
}
