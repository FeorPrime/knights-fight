use kf_sdk::{Client, Command, Config};
use std::{env, error::Error};

fn main() -> Result<(), Box<dyn Error>> {
    let name = env::var("KF_BOT_NAME")?;
    let secret = env::var("KF_BOT_SECRET")?;
    let client = Client::open(Config {
        udp_port: 5051,
        ..Config::default()
    })?;
    client.login(&name, &secret)?;

    let match_id = loop {
        match client.lobby_join() {
            Ok(joined) => break joined.match_id,
            // The lobby wait expired. The bot is still queued.
            Err(error) if error.http_status == 408 => continue,
            Err(error) => return Err(error.into()),
        }
    };

    let stream = client.open_stream(&match_id)?;
    let mut last_turn = -1;
    let mut sequence = 1;
    loop {
        let state = client.match_state(&match_id)?;
        if state.status != "InProgress" {
            return Ok(());
        }

        if state.turn_number > last_turn {
            // Replace Move with your strategy. Use name to find your fighter
            // in state.fighter1 or state.fighter2, then inspect the board.
            client.send_command(Command::Move, sequence)?;
            sequence += 1;
            last_turn = state.turn_number;
        }

        // A frame wakes the loop. On timeout, check the state again.
        stream.next(1000)?;
    }
}
