package main

import (
	"errors"
	"log"
	"os"

	kfsdk "kf.sdk/wrappers/go"
)

func main() {
	if err := run(); err != nil {
		log.Fatal(err)
	}
}

func run() error {
	name, secret := os.Getenv("KF_BOT_NAME"), os.Getenv("KF_BOT_SECRET")
	if name == "" || secret == "" {
		return errors.New("set KF_BOT_NAME and KF_BOT_SECRET")
	}

	config := kfsdk.DefaultConfig()
	config.UDPPort = 5051
	client, err := kfsdk.Open(config)
	if err != nil {
		return err
	}
	defer client.Close()

	if _, err := client.Login(name, secret); err != nil {
		return err
	}

	var matchID string
	for {
		joined, err := client.LobbyJoin()
		if err == nil {
			matchID = joined.MatchID
			break
		}
		var sdkError *kfsdk.SdkError
		if !errors.As(err, &sdkError) || sdkError.HTTPStatus != 408 {
			return err
		}
		// The lobby wait expired. The bot is still queued.
	}

	stream, err := client.OpenStream(matchID)
	if err != nil {
		return err
	}
	defer stream.Destroy()

	lastTurn := -1
	var sequence uint32 = 1
	for {
		state, err := client.MatchState(matchID)
		if err != nil {
			return err
		}
		if state.Status != "InProgress" {
			return nil
		}

		if state.TurnNumber > lastTurn {
			// Replace CommandMove with your strategy. Use name to find your fighter
			// in state.Fighter1 or state.Fighter2, then inspect the board.
			if err := client.SendCommand(kfsdk.CommandMove, sequence); err != nil {
				return err
			}
			sequence++
			lastTurn = state.TurnNumber
		}

		// A frame wakes the loop. On timeout, check the state again.
		if _, err := stream.Next(1000); err != nil {
			return err
		}
	}
}
