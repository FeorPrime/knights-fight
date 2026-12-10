import os

from kf_sdk import Client, Command, Config, SdkError


def main():
    name = os.environ['KF_BOT_NAME']
    secret = os.environ['KF_BOT_SECRET']
    with Client.open(Config(udp_port=5051)) as client:
        client.login(name, secret)

        while True:
            try:
                match_id = client.lobby_join().match_id
                break
            except SdkError as error:
                if error.http_status != 408:
                    raise
                # The lobby wait expired. The bot is still queued.

        last_turn = -1
        sequence = 1
        with client.open_stream(match_id) as stream:
            while True:
                state = client.match_state(match_id)
                if state.status != 'InProgress':
                    return

                if state.turn_number > last_turn:
                    # Replace MOVE with your strategy. Use name to find your fighter
                    # in state.fighter1 or state.fighter2, then inspect the board.
                    client.send_command(Command.MOVE, sequence)
                    sequence += 1
                    last_turn = state.turn_number

                # A frame wakes the loop. On timeout, check the state again.
                stream.next(1000)


if __name__ == '__main__':
    main()
