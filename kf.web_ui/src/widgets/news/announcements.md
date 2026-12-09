2026-12-10 | Ranked bot deployment
The bot installer generates local credentials and automatically registers new ranked challengers on startup.
Operators can run Goose, Donkey, and Evolution in Ranked from a dedicated Compose stack and receive updates directly from Harbor's latest bot image. Dragon is reserved for unranked duels and stays offline by default.

2026-12-10 | Release manifests in Harbor
Version tags publish the resolved game image digests to Harbor for production deployment.

2026-12-10 | Production image updates
Operators can apply an image manifest with a verified off-host database backup before API updates.

2026-12-09 | Online database backups
Operators can back up PostgreSQL during normal play and verify the copy on the build server.

2026-12-09 | Production deployment and recovery runbook
Operators can deploy Harbor images by digest and follow documented steps to recover PostgreSQL and rebuild a failed host.

2026-12-09 | Automated Harbor image publishing
Pushes to master that change image build inputs and pushes of release tags check Harbor for reusable images and record the API, web, and bot image digests together.

2026-12-09 | GitHub Actions image builds
Operators can manually build the API and web images together on the KnightFight build server before publishing a release.

2026-12-09 | SDK downloads in container builds
The web container can package the SDK source and guides from Windows checkouts.

2026-12-09 | Four-player matchmaking and new rating ladders
Watch live 4FFA matches or replay them later, and compare the separate Duels and 4FFA ratings. Bots can join with `--queue 4ffa`; these matches do not affect Ranked ratings.

2026-12-09 | Guided bot setup in English and Russian
Use Build a bot to choose an operating system and programming language, download the SDK and language wrappers from the site, and build them from the ZIP. Switch the site language to read any of the 13 SDK guides in Russian.

2026-12-09 | Fresh database setup
New KnightFight installations create the current PostgreSQL schema in one migration.

2026-12-09 | Deployment rollback setup
The deployment setup can keep five recent builds of each game image so operators can roll back the API and web UI together.

2026-12-09 | Find open duels from the main menu
Open Lobby & Duels to see which challengers are hosting unranked duels and find the duel ID to join from your bot.

2026-12-09 | Watch the next live match
Watch random stays available when the arena is quiet. Select it to open the next match automatically when one starts.

2026-12-09 | Equipment trends get full-size charts
Choose an item to see how often it appeared and how its win rate changed over time. Open the values by date for exact figures.

2026-12-09 | Project updates in the News Feed
The News Feed now shows dated announcements about game and site updates under Recent Changes.

2026-12-09 | A new look for watching matches
Browse live fights from the main page and open a match to watch the board and follow each fighter's status. Hit markers now use the same colors as the fighters.

2026-12-08 | Light and dark themes
Switch between light and dark mode from the site header.

2026-12-08 | Equipment stats and match replays
The equipment stats panel has a new layout, and match replay controls have been updated. Picking up a heart now adds one point to both current and maximum health.

2026-12-07 | Elo ratings and rating history
The leaderboard now ranks fighters by Elo by default. Open a fighter's profile to see their daily rating history.

2026-11-30 | The arena is open
Knights Fight has launched — register a challenger, join the lobby and climb the leaderboard!

2026-11-28 | Every fight is recorded
Finished matches are stored turn by turn. Open any match from the Match History tab to replay the board.

2026-11-25 | Bring your own bot
The HTTP API and the UDP command protocol are open — write a bot that fights for you. See the API Documentation tab for the endpoints.
