# Dragon Dueling Bot Implementation Plan

**Status** — Implemented in the working tree. Live replay benchmarks ran for both startup targets. Neither counter passed promotion, so the live duel loop remains gated. Dragon-specific duel lifecycle and replay-to-simulator parity coverage are still pending.

**Goal** — Run Dragon as a persistent KnightFight bot that learns counters for specific challengers from public replays and plays unranked duels.

**Architecture** — Add an opt-in `kf.bot dragon <config.json>` command. Dragon uses public read endpoints for training, the game engine for evaluation, and the existing SDK for authenticated duel play. Save learning state under `bots/` beside the existing local bot configuration.

**Baseline** — Olzhiro4ka (1) and EE_nota (2) are the startup targets. A live API probe returned 50 and 39 replay frames respectively for one match each. The stats endpoint returns 20 match records per page. Public docs can reference [Swagger](https://knights-fight.ru/api/swagger/index.html).

## 1. Fetch and normalize replays

**Files** — Add `kf.bot/Dragon/DragonReplaySource.cs` and `kf.bot.Tests/DragonReplayTests.cs`.

- [ ] Add fixtures covering page boundaries, duplicate matches shared by the two challengers, terminal draws, and missing histories. Use synthetic fixtures shaped like the live responses.
- [ ] Implement `RefreshAsync(int challengerId, CancellationToken ct)` on the replay source. Read `GET /api/challenger/{id}/stats?page=N`, then `GET /api/match/{id}/history?roster=1` for newly discovered finished matches. Use the configured API origin, paginate by the response metadata, and deduplicate by match ID across pages and challengers. Scan from page zero on refresh so insertions and delayed publication can be recovered. Keep a failed fetch eligible for retry and use bounded requests with cancellation and backoff.
- [ ] Normalize each usable pair of consecutive frames into prior state, fighter slot, and resolved command. Match the challenger against the recorded roster or fighter identity. Derive command labels from `ActionPopped` events and verify the live no-op representation before mapping it. Skip incomplete or ambiguous transitions and exclude four-player matches from duel training. Keep replay date, ID, and archived starting states for the benchmark.
- [ ] Run `dotnet test kf.bot.Tests --filter FullyQualifiedName~DragonReplayTests`. Verify a transient failure followed by a refresh fetches the missing replay exactly once into the training set.

## 2. Learn and validate a counter per challenger

**Files** — Add `kf.bot/Dragon/DragonOpponentModel.cs`, `DragonTrainer.cs` in the same folder, and `kf.bot.Tests/DragonTrainerTests.cs`. Review `kf.bot/Gameplay/TurnSimulator.cs` and `BotStrategy.cs` before reusing their entry points.

- [ ] Test that a predictable opponent produces different recommendations for distinct loadouts, that a tied score fails promotion, and that replay IDs never overlap across splits.
- [ ] Train action frequencies keyed by both loadouts, range, relative facing, and field-edge danger. Back off to broader opponent-specific buckets when fewer than 10 observations exist in a bucket, then smooth the action distribution so unseen responses retain some weight.
- [ ] Evaluate idle, move, turns and both attacks using `TurnSimulator.Resolve`. Score expected changes in health and field safety against the opponent's action probabilities. Try a small fixed grid of damage and field-safety weights. First add a parity test against consecutive recorded frames for mechanics the policy relies on, including shrink, utility and pickups. Fix meaningful simulator mismatches before relying on the benchmark.
- [ ] Use a deterministic chronological 60/20/20 split by whole match, ordered by UTC start and ID. Require at least five usable matches in each evaluation partition. Train the opponent model on the oldest 60%, tune the counter on the middle 20%, then compare the locked counter and all five basic strategies on the newest 20%. Simulate paired games using archived starting positions, equipment, bonus state, and the same random seeds. Let the opponent model respond to each simulated state so it can react to changed moves. Score a win as 1, a draw as 0.5 and a loss as 0. Promote only when the candidate's mean exceeds every basic strategy's score on the held-out set. Freeze each promotion report with its dataset, split, candidate parameters and seeds.
- [ ] Run `dotnet test kf.bot.Tests --filter FullyQualifiedName~DragonTrainerTests`. Use the archived starting setups to measure performance against the learned opponent model and report live results independently.

## 3. Persist learning, rankings and loss streaks

**Files** — Add `kf.bot/Dragon/DragonStateStore.cs`, `DragonLearning.cs` in the same folder, and `kf.bot.Tests/DragonLearningTests.cs`.

- [ ] Persist target IDs, replay cache, eligible retry work, policy reports, processed duel IDs, selected strategies, outcomes, refresh timestamps and per-opponent streaks in versioned local state tied to the configured server and bot. Write via a temporary file and atomic replacement, with exclusive ownership by one process. Keep credentials in the existing config file.
- [ ] Run initial learning on startup and refresh all tracked challengers every 24 hours using an injectable `TimeProvider`. Enqueue newly identified opponents immediately after their first duel. Persist pending name-to-ID resolution for retries using the public challenger directory. Keep the last validated policy when an update fails evaluation or the API is unavailable.
- [ ] For opponents without a validated counter, rate each of Duel, Center, BonusThenCenter, Flank and BonusThenDuel using `(wins + 0.5 * draws + 1) / (games + 2)` from completed Dragon duels using that strategy. Shuffle tied scores and sample uniformly from the top two after ranking. Learned-policy games do not contribute to basic-strategy ratings.
- [ ] Count consecutive losses independently by opponent. A win or draw resets that opponent's count. Each tenth consecutive loss enqueues an immediate refresh and retraining before the next duel against that opponent. Persist the trigger and retain it until a training attempt finishes successfully, even if that attempt yields no promoted policy. Record results once per match ID.
- [ ] Run `dotnet test kf.bot.Tests --filter FullyQualifiedName~DragonLearningTests`. Cover day rollover, targeted loss counts, duplicate completion, restart with pending work, policy retention, and deterministic top-quartile selection with injected randomness.

## 4. Host recurring duels

**Files** — Add `kf.bot/Dragon/DragonDuelRunner.cs` and `kf.bot.Tests/DragonDuelTests.cs`. Modify `kf.bot/Cli/BotProgram.cs`, `kf.bot/Gameplay/BotRunner.cs`, and `kf.bot/readme.md`.

- [ ] Wire the Dragon CLI to the existing bot configuration, connection and cancellation token. Wait until both startup targets have validated policies before opening the first duel. While waiting for training data or a passing benchmark, report the replay counts, scores and next retry time.
- [ ] Reuse SDK `OpenDuel` and `WaitForDuel`. Retain the same offer after a timeout, reauthenticate on session expiry, and retry transient failures with bounded backoff. Persist the active offer and accepted match ID so restarting can resume. On an ambiguous open failure, check the SDK duel list for Dragon's offer before retrying. Check the server's offer and match lifecycle in integration tests so a retry does not open a second offer during an active match.
- [ ] Extract the per-match decision hook from `BotRunner` so Dragon can supply either an instance of an existing basic strategy or an already validated opponent policy. Return the authoritative terminal match state to Dragon for result accounting. Pin the policy or basic strategy at match start, so a background refresh cannot alter an in-flight duel. Resolve the fighter slot from state before attributing the result. Record the result and opponent before reopening.
- [ ] Run `dotnet test kf.bot.Tests --filter FullyQualifiedName~DragonDuelTests` with the native SDK built. Exercise the first-duel gate, a known challenger, an unfamiliar challenger, timeout reuse, restart and two successive completed duels against a local in-process server. Run `dotnet build knights_fight.slnx` and the bot, engine and API test suites. Verify against the public service with a read-only training run before an operator starts the live duel loop.
- [ ] Document configuration, local state, logs and how to interpret the benchmark. Publish a dated News Feed entry when Dragon becomes a feature players can duel.
