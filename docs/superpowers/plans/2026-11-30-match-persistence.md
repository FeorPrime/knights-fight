# Match persistence refactoring

Status: normalized persistence and automatic startup backfill implemented. Legacy mirroring retained for rollback.

## Current behavior and failure modes

- `MatchHistoryStore` stores the full HTTP turn frame as text under `(MatchId, TurnNumber)`. Every turn repeats the start timestamp and fighter identity. Match listing selects the last turn of every match and deserializes its full board and event history for that turn just to get summary fields. One unreadable frame can break the archive list.
- `TurnService` advances the engine and publishes SSE before saving. Failed writes stay in an unbounded process-local FIFO. A failed head write blocks persistence for every match while the engine continues to advance. A crash can lose turns spectators already saw, including the result. A match with no saved turns leaves no durable record.
- A retry can overwrite an existing frame. Scoring is guarded by insertion of a terminal **turn**, so it cannot reconcile a changed result on an existing key or enforce one result per match. It resolves identities by name at save time and updates cached counters. The semaphore only serializes writes in one process.
- List, detail and state prefer memory, history comes from Postgres, and both SSE endpoints depend on memory. A restart can strand archived matches with an `InProgress` snapshot and no running engine to finish them.

## Target storage and write path

1. `Matches` owns the match UUID, UTC start time, lifecycle, and latest committed turn pointer. Use a composite foreign key for the pointer so it can only reference a turn of the same match. Index the listing by start time and UUID. Persist the match, both participants and a versioned initial snapshot before making it visible to the lobby or turn clock.
2. `MatchParticipants` has one row per slot (1 or 2), keyed by match and slot, with the original fighter ID and display name and an optional FK to the immutable challenger PK. Capture the FK at creation for new matches. Preserve the display name for historical rendering and retain the participant if the account goes away.
3. `MatchTurns` stores immutable resolved turns keyed by match and turn number. Keep board state and ordered events in a versioned JSONB payload, with mutable fighter state stored by slot and stable fighter identity reconstructed from participants. Keep event subject IDs and descriptions as recorded. Store the initial snapshot separately from resolved history so it cannot add a synthetic turn to the history endpoint. Map storage records to the existing HTTP DTOs.
4. `MatchResults` has one row per finished match, referencing its terminal turn, with an explicit draw or winning slot and the two credited challenger IDs when both identities are known. Apply both contender counter deltas in the same transaction as the terminal turn and result insert, using atomic database increments. Keep existing counters as the externally visible projection for this rollout, including historical totals that cannot be reconstructed.
5. Resolve at most one uncommitted turn per match. Retain the prepared turn until commit, hold that match out of further resolution, and keep unrelated matches progressing. Promote the committed snapshot and publish SSE only after commit. Use a conditional head update and unique keys to enforce ordering and deduplicate ambiguous retries. Treat same-key/same-content as success and same-key/different-content as an integrity fault. Test the engine handoff explicitly so a prepared terminal turn cannot release its challengers back to matchmaking before commit.
6. Read list and detail from match headers and participants. Read state from the committed snapshot and history from ordered turns. Keep the current live-only SSE scope and use committed state for the initial event. A reconnect can catch up via state/history if the process dies between commit and publish. Keep a single active engine writer for this rollout.
7. Record interrupted matches explicitly when startup takes ownership after the previous writer has stopped. Retain the last committed snapshot and never award a result for interruption. For this rollout preserve the recorded status in existing GET responses and keep interrupted matches out of live SSE and lobby eligibility. An explicit public interrupted status requires a contract change. Automatic battle resumption is separate work. The spectator DTO contains a buffered-move count, for example, rather than the queue needed to resume combat.

## Normalize the legacy data

Run a read-only inventory on a restored Postgres copy before sizing production downtime. Count groups, rows, gaps, invalid JSON or shapes, ID and turn-number mismatches between columns and the frame/state, conflicting UTC starts or fighter identities within a group, and inconsistent terminal sequences. Capture a baseline of challenger counters by PK. Use a version-specific importer that validates required fields and accepted enum values explicitly.

- Preserve UUIDs, recorded turn numbers, event order, and display values. Use the agreed start and participant values across the group and the highest recorded turn as the head. Preserve gaps and report them. Early games with no stored frames cannot be recovered from this table.
- Require agreement between the relational key and both copies of the frame identity and turn number. Quarantine the entire match group on malformed payloads, conflicting metadata, multiple terminal frames, or turns after a terminal frame. Keep original rows and diagnostics. Keep cutover blocked until every exception is repaired or explicitly accepted with a documented serving path. A legacy final `InProgress` frame becomes an internally interrupted match once the original writer is offline.
- Link a legacy participant only when a unique exact-name row and available identity evidence support it. Flag ambiguous or missing links and preserve historical identity in the participant row. Treat otherwise valid finished matches as historical results, with no replay of counter mutations. Compare attributable imported outcomes to the counter baseline as a reconciliation report. Investigate mismatches without silently resetting totals or inferring missing matches.

## Deployment and rollback

Deploy a single API instance using the existing stop-and-replace deployment. On startup the API applies the additive EF migration, imports missing legacy history, and marks previously active normalized matches interrupted before starting HTTP, UDP, or the turn clock. No separate backfill command is required. If a legacy group fails validation, startup fails with the match ID in its report. The source rows remain available for diagnosis and valid groups committed earlier are reusable on retry.

Each newly committed resolved turn is mirrored into the legacy table in the same PostgreSQL transaction. Finished results update the existing counters in that transaction as well. To roll back, stop the new writer before starting the earlier binary against the same database. That binary can read the mirrored turn history and counters. Initial snapshots of zero-turn matches are only visible through the new binary. Neither binary resumes an interrupted battle. Keep the legacy table through the rollback window. Retiring it requires a later deployment.

The offline `match-history-inventory` command remains available to inspect an existing database and compare historical outcomes with the existing counters. The `match-history-backfill` command is available for rehearsals and repair on a quiescent copy.

## Acceptance checks

- Test with PostgreSQL for FK and uniqueness enforcement, concurrent scoring, commit-before-broadcast, duplicate retries after an ambiguous commit, immutable-key conflicts, and a failing match while another continues.
- Rehearse restart and rollback with active, finished and zero-turn matches. Exercise migration reruns, missing and ambiguous participants, malformed frames, gaps and conflicting terminal records. Confirm the leaderboard preserves the pre-cutover totals and applies exactly one new result.
- Run `dotnet test kf.api.Tests`, including endpoint contract and SSE tests, plus `dotnet test kf.game.Tests` and `dotnet test kf.bot.Tests`. Compare legacy and normalized DTOs on representative historical matches and verify that match listing reads no turn payloads.
