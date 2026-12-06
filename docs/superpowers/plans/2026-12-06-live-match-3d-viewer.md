# Live match 3D viewer implementation plan

> **Status:** implemented in the web UI. Browser/WebGL manual verification remains outstanding.
>
> **Goal:** Let spectators watch a live match on the existing `/match/{matchId}` page as a lightweight 3D battlefield, with simplified knight models that visibly move, turn, attack, take damage, and fall as the match state changes.
>
> **Scope:** Web UI only. Reuse the anonymous match state endpoint and per-match SSE contract. Preserve the existing 2D board, HUD, event feed, finished-match result, and polling fallback as the reliable alternative renderer and recovery path.

## Product and rendering decisions

- Use **Three.js through `@react-three/fiber`** for the scene and React integration. Keep the existing React app and use the current Vite/WebGL browser support. Add only the rendering packages needed for this viewer, with compatible versions and the Bun lockfile updated.
- Build knights from simple Three.js geometry in code. A recognizable silhouette uses a colored body, helmet/head, plume, shield and short weapon. Use two team palettes. Do not require image assets, external model downloads, custom modeling tools, or a backend asset pipeline.
- Build the battlefield as a perspective 20×20 tiled floor. Mark the playable bounds with a contrasting rim, animate the rim when the board shrinks, and represent bonuses with simple distinct colored meshes. Keep the current board coordinates and bonus visibility semantics.
- Treat the server snapshot as authoritative. Interpolate movement between successive snapshots for presentation, but do not predict turns or infer combat outcomes. Use event types and subject IDs to trigger brief attack, hit, shield, and elimination cues. On reconnect or a turn gap, snap/interpolate from the latest complete snapshot without replaying missed combat.
- Use a fixed, slightly elevated three-quarter camera for the first release. Provide a reset-camera affordance only if orbit/zoom controls are enabled. No free camera, player controls, match replay controls, shadows-heavy rendering, or realistic character animation in this scope.
- Keep accessibility and device coverage: descriptive text/labels outside the canvas, usable live state/HUD and event feed, `prefers-reduced-motion`, WebGL failure fallback to 2D, and a narrow-screen layout.
- Keep the route and API contract unchanged. Do not add endpoints or modify the engine, persistence, SSE frames, or authorization.

## Existing foundation

- `kf.web_ui/src/pages/match/MatchPage.tsx` owns `/match/:matchId`.
- `kf.web_ui/src/widgets/match/MatchView.tsx` consumes `GET api/match/{id}/state`, `GET api/match/{id}/stream`, and finished-match history. It already selects the newest snapshot, maintains the event feed, polls every 2 seconds as stream fallback, and treats finished matches specially.
- `kf.web_ui/src/entities/match/model.ts` provides complete board snapshots, fighter position/direction/HP/equipment, bonuses, status, and event records.
- `kf.web_ui/src/widgets/match/Board.tsx`, `MatchHud.tsx`, and `EventFeed.tsx` provide the 2D renderer and useful DOM fallback. The Vite dev proxy buffers SSE, so the existing direct-to-API stream path must remain.
- `kf.game/Engine/TurnResult.cs` emits complete per-turn snapshots and events including `Moved`, attack, damage, shield, board shrink, and game-ended events. `Description` remains the human-readable event source.

## Phase 1: scene skeleton and model

1. Add the 3D packages to `kf.web_ui/package.json` and update `bun.lock` with Bun. Confirm the selected package versions support React 19 and Vite 8.
2. Add a `widgets/match-3d/` (or equivalent focused match-viewer folder) containing the canvas scene, coordinate mapping, board tile/bounds rendering, bonus meshes, and procedural knight components.
3. Define and document the mapping from game coordinates `(x, y)` to world coordinates. Keep cell centers stable, orient fighter models from `direction`, and make fighter colors correspond to existing Fighter 1 / Fighter 2 identity.
4. Add unit/component tests for coordinate mapping, facing transforms, bounds coverage, and both fighters/bonuses represented in the scene. Use a mocked canvas/WebGL boundary where jsdom cannot create a real renderer.
5. Keep the renderer lazy-loaded so users who never open a match do not download Three.js code.

## Phase 2: live state, transitions, and events

1. Integrate the viewer at the match board location in `MatchView`, passing the already-selected authoritative `state` and the current turn frame/events. Do not create a second SSE subscription.
2. Retain a previous/current snapshot pair for presentation only. Interpolate position and rotation over the interval between frames, with a bounded transition so delayed SSE frames do not cause excessive motion.
3. Trigger short event cues from current frame events: weapon attack/target flash, damage flash or recoil, shield flash, collected bonus disappearance, board rim shrink, and death/final result pose. Match `subjectId` to fighter IDs and use positions when supplied.
4. Ensure duplicate SSE frames and polling updates for the same `turnNumber` do not replay cues. When the viewer mounts after a reconnect, treat its first state frame as a baseline and avoid animating old events.
5. Continue to render `MatchHud`, event feed, result splash, and existing finished history behavior from the same state. If live stream fails, the current polling fallback continues to update the 3D scene.
6. Add tests for turn-to-turn interpolation, first-frame behavior, repeated frames, turn gaps/reconnects, finished state, and reduced-motion immediate transitions.

## Phase 3: controls, resilience, and polish

1. Add a small viewer mode control that toggles 3D and the existing 2D board. Prefer 3D by default only when WebGL initializes successfully. Preserve the user's selected mode for the current page session.
2. Handle WebGL context loss, renderer initialization errors, and unsupported environments by switching to the existing 2D Board and showing concise status text. Do not let canvas failure hide the match HUD/feed or turn stream.
3. Add touch-friendly zoom/rotation only if included after validating a stable Three.js controls package and keyboard-accessible operation. For the initial scope, a fixed camera is sufficient.
4. Tune mesh count, device pixel ratio, and renderer settings for mobile. Avoid per-cell complex materials, expensive dynamic shadows, post-processing, and unbounded animation loops. Pause rendering when the page is hidden where supported.
5. Verify production chunking and lazy import, keyboard and reduced-motion behavior, responsive sizes, and the 2D fallback.

## File map

| Path | Change | Responsibility |
|---|---|---|
| `kf.web_ui/package.json`, `kf.web_ui/bun.lock` | Modify | Add compatible 3D dependencies and lock them with Bun |
| `kf.web_ui/src/widgets/match-3d/` | New | Canvas scene, coordinate conversion, geometry knights, floor/bounds, bonuses, transitions and renderer error handling |
| `kf.web_ui/src/widgets/match/MatchView.tsx` | Modify | Select 2D/3D view, pass the existing state/frame, preserve all existing live/fallback behavior |
| `kf.web_ui/src/widgets/match/index.ts` | Modify if needed | Export the viewer integration cleanly |
| `kf.web_ui/src/widgets/match-3d/*.test.ts(x)` | New | Scene data/transition and fallback tests |
| `kf.web_ui/src/widgets/match/MatchView.test.tsx` or existing page tests | Modify | Verify one stream source, view selection, match changes, fallback, and retained HUD/feed/result |

Do not modify `ApiMap.cs`, endpoint DTOs, API stream behavior, `kf.game`, or persisted history. The current frame contains complete snapshots and is sufficient for the viewer.

## Acceptance criteria

- Opening an active `/match/{id}` shows a three-dimensional tiled battlefield with two clearly distinct simplified knights oriented to their current direction.
- Positions, direction, board bounds, bonuses, hit points, status, and winner correspond to the latest server snapshot.
- New turns animate fighter movement smoothly and show concise attack/damage/shield/bonus/shrink cues where the available event data supports them.
- The viewer uses the existing SSE subscription and API_ORIGIN development bypass. Stream failure still receives polled state updates.
- A late subscriber or reconnect renders the latest snapshot correctly without inventing a path through missed turns.
- Finished matches remain visible with their final state/result and the current event/history behavior.
- The 2D board remains selectable and automatically available on WebGL/context failure. HUD and event feed remain usable in either mode.
- Reduced-motion users receive state updates without decorative transition animation. Canvas has an accessible label and equivalent state remains available in DOM text.
- `cd kf.web_ui && bun run build`, `bun run test`, and `bun run lint` pass. Manually verify dev SSE and production build in a browser at desktop and narrow mobile widths.

## Effort estimate

For one developer familiar with React/Three.js, approximately **8–12 working days** for the scoped first release. Package/scene setup and procedural assets: 2–3 days. State integration and event animation: 3–4 days. fallback/accessibility/responsive tuning and tests: 2–3 days. Browser validation and fixes: 1–2 days. This assumes stylized geometric knights, fixed camera, no bespoke art, no replay timeline, and no backend changes.

## Risks and mitigations

- **Canvas and bundle cost:** lazy-load the scene and keep the 2D renderer as fallback.
- **Frame cadence is 500 ms:** interpolate only between authoritative snapshots and keep motion brief enough to follow actual turn cadence.
- **Events lack animation trajectories:** use current/previous positions and event positions for simple cues. Do not claim exact weapon paths where the event contract does not provide them.
- **SSE starts with a state frame:** treat it as baseline. Animate only subsequent unique turn frames.
- **SSE buffering in development:** reuse the current direct API origin logic and do not route this through the Vite proxy.
- **Lost frame or reconnect:** complete snapshots allow direct recovery. Do not replay animations for turns the viewer did not observe.
- **Graphics performance varies:** use procedural low-poly geometry, bounded pixel ratio, no expensive shadows/postprocessing, and provide the tested 2D option.
