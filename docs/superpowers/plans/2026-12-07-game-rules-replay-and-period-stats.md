# Game rules, replay, and period statistics

**Status: implemented; manual browser smoke checks pending.**

## 1. Gameplay rules

- [ ] Resolve both normal move intents together in `kf.game/Engine/Game.cs` from the positions at the start of the movement phase. A living fighter blocks an occupied square even if moving away. If both fighters claim the same empty tile, block both. Reject ordinary swaps and Horse moves that cross an occupied tile; a blocked move stays at its origin. Apply Reverse before checking the path. Preserve out-of-bounds damage and the intentional TP swap. Audit Hammer, Grappling Hook, and Ring so forced movement cannot stack fighters.
- [ ] Draw without replacement within each category: two different main weapons, two different offhand items, and two different spawned bonus types. Use the injected RNG with a bounded candidate pool. Give `TurnSimulator` a snapshot-based initialization path that preserves exact loadouts and remaining bonus slots, including duplicates in existing matches. Check bot candidate generation against the new collision rules; the server remains authoritative.
- [ ] Make Heart an active item granting **+4 current and +4 maximum HP** for the rest of the match. For example, 2/3 becomes 6/7, preserving missing HP. Register Heart in `ActiveBonuses` and keep it visible after damage. Reuse the existing pickup and Heart events, with value 4 for `BonusHeartApplied`. Verify live state, history, and SDK consumers preserve max HP and active items; do not reinterpret old frames.
- [ ] Test slot symmetry, occupied and contested tiles, swaps, Horse and Reverse, forced movement and TP, deterministic unique draws, snapshot fidelity, and Heart pickup at full and partial HP. Verify blocked moves cannot collect a bonus at the destination.

## 2. Rules documentation

- [ ] Add `docs/rules.md` as the player-facing reference. Link it from `readme.md` and the bot/SDK usage docs. Cover the board, turn order and command queue, movement conflicts, attack patterns, offhand and forced movement, item uniqueness, every bonus, shrinking-field damage, and win/draw conditions. Include a contested-move example and a Heart pickup example. Verify the examples against engine tests before publishing. When period stats ship, document scoring, date boundaries, and what counts as item usage.

## 3. Top HP panels and history playback

- [ ] Move the shared `MatchHud` above the board in `MatchView`, in both DOM and visual order. Make both HP panels visible on live, replay, and embedded views; check mobile, desktop, and fullscreen in 2D and 3D.
- [ ] Replay stored frames from `GET /api/match/{id}/history`, without re-simulating old matches. Keep the history array contract. Begin with the earliest recorded frame; expose the stored turn-zero snapshot additively only if needed, and never fabricate one. Add Play/Pause, Restart, previous/next turn, a scrubber, and speed controls. Show the final result by default; playing from the end starts at the first frame. Stop at the last frame and clean up timers on navigation.
- [ ] Synchronize board, HP, and events to the selected replay turn. Animate sequential playback, snap on seeks, and respect reduced motion. Keep live SSE/polling and the result splash from overriding active replay. Handle missing, single-frame, and interrupted history. Test playback with fake timers, HUD synchronization, live updates, and 3D fallback.

## 4. Period stats and mini charts

- [ ] Extend the existing challenger, equipment, and leaderboard stats contracts. Offer Last 7 days, Last 30 days, Last 90 days, and All time. Use match start dates (`PersistedMatch.StartedAt`) in UTC with inclusive start/exclusive end. Return resolved boundaries and bucket dates; use daily buckets for 7/30 days, weekly for 90 days, and calendar months for all time. Keep requests without a period backward compatible.
- [ ] Calculate dated wins, losses, draws, and opponent records from persisted `MatchResult` outcomes and participant slots. Exclude active/interrupted matches from scored stats. Keep all-time leaderboard counters and distinguish them from recorded trend coverage; do not invent dates for legacy results. Preserve 3 points per win, 1 per draw, then tie-break on wins and ID. Filter personal match history and opponent summaries by the same period and reset pagination when it changes.
- [ ] Reuse `EquipmentStatsQuery` and `MatchItemUse` for personal and global item totals and trends. Usage means one equipped weapon/offhand appearance or collected bonus per fighter, match, and item, not attack count. Count appearances and results; win rate is wins divided by appearances and is unavailable when there are none. Filter personal item stats to that challenger. Check backfill coverage and use batched/grouped queries.
- [ ] Show accessible inline trend charts for wins/losses/draws and item appearances/win rate with exact values and dates available in text. Zero-fill known empty count buckets; leave gaps for missing records and undefined rates. Test UTC boundaries, empty periods, legacy coverage, attribution, draw and rate math, and period changes in the UI.

## 5. Leaderboard search and personal stats

- [ ] Add a labelled, clearable leaderboard search box with debounced server-side case-insensitive name matching. Search all challengers in the selected period, not only displayed rows. Compute global rank before filtering and apply the limit afterward. Keep empty search behavior and test a fighter outside the default top 20, ties, and no results.
- [ ] Use labelled green wins, red losses, and neutral draws in personal totals and match rows; don't rely on color alone. Add opponent avatars to history rows and best/toughest opponent cards. Generate optional URLs with `AvatarUrl.For(id)`; fall back to initials and retain profile links.

## Delivery and verification

- [ ] Ship engine rules with the rules page first. Replay can ship independently. Ship period aggregation before charts and period-aware search. For HTTP changes keep `ApiMap.cs`, endpoint DTOs/`AppJsonContext`, frontend API clients, and `readme.md` / `dev.readme.md` aligned; preserve current route names and run `EndpointContractTests`.
- [ ] Run the solution build, game/API/bot tests (build `kf_sdk_c` for bot integration), and `bun run test`, `bun run lint`, and `bun run build` in `kf.web_ui`. Smoke-test an old replay, a new match, and a challenger with no recorded matches in the selected period.
