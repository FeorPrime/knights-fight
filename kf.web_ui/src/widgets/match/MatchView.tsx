import { useQuery } from '@tanstack/react-query';
import { lazy, Suspense, useCallback, useEffect, useMemo, useState } from 'react';
import { getBonusEffects } from './getBonusEffects';
import { WatchBackLink } from '@/shared/ui/WatchLink';
import { BOARD_SIZE, matchApi, matchFighters, matchWinner, type MatchEventFrame, type MatchState, type Position } from '@/entities/match';
import { API_ORIGIN } from '@/shared/api/client';
import { createSSE } from '@/shared/lib/sse';
import { movementTraces } from './movementTraces';
import { Board } from './Board';
import { EventFeed, type MatchFeedEntry } from './EventFeed';
import { MatchHud } from './MatchHud';

const MatchScene = lazy(() => import('@/widgets/match-3d/MatchScene').then((module) => ({ default: module.MatchScene })));

/**
 * How many events the feed keeps. The list grows for the whole match, so it needs
 * a ceiling.
 */
const MATCH_FEED_LIMIT = 100;

type MatchViewProps = {
    matchId: string | undefined;
    embedded?: boolean;
    autoPlayReplay?: boolean;
    onLiveMatchEnded?: (matchId: string) => void;
    onMatchEnded?: (matchId: string) => void;
};

export function MatchView(props: MatchViewProps) {
    const [fullscreen, setFullscreen] = useState(false);
    const onToggleFullscreen = useCallback(() => setFullscreen(current => !current), []);
    return <MatchViewer key={props.matchId} {...props} fullscreen={fullscreen} onToggleFullscreen={onToggleFullscreen} />;
}

function MatchViewer({ matchId, embedded = false, autoPlayReplay = false, onMatchEnded, onLiveMatchEnded, fullscreen, onToggleFullscreen }: MatchViewProps & {
    fullscreen: boolean;
    onToggleFullscreen: () => void;
}) {
    const [cursor, setCursor] = useState<number>();
    const [playing, setPlaying] = useState(false);
    const [sequential, setSequential] = useState(false);
    const [speed, setSpeed] = useState(1);
    const { data, isLoading } = useQuery({
        queryKey: ['match', matchId],
        queryFn: () => matchApi.getState(matchId ?? ''),
        enabled: Boolean(matchId),
        // The stream is the live source; this poll is the fallback that keeps the
        // board moving when the stream dies - the same pattern the newcomers panel uses.
        // It stops on a failed request and on a finished match, so a dead match id
        // does not turn into an endless loop of failing requests.
        refetchInterval: (query) =>
            query.state.status === 'error' || ['Finished', 'Interrupted'].includes(query.state.data?.status ?? '')
                ? false
                : 2_000,
    });

    // The live frame and the feed both belong to one match. Tagging them with the
    // match id lets a route change drop the old match's data during render, instead
    // of through a state reset inside the effect (which oxlint rightly flags).
    const [live, setLive] = useState<{ matchId: string; frame: MatchEventFrame | null; previous: MatchEventFrame | null }>({
        matchId: '',
        frame: null,
        previous: null,
    });
    // The feed keeps the events of every turn, newest first. A turn resolves every
    // 500 ms, so a feed that only held the latest turn would be unreadable.
    const [liveTurns, setLiveTurns] = useState<MatchEventFrame[]>([]);
    const [feed, setFeed] = useState<{ matchId: string; entries: MatchFeedEntry[] }>({
        matchId: '',
        entries: [],
    });
    const [observedProgress, setObservedProgress] = useState<{ matchId: string; wasInProgress: boolean }>({
        matchId: '',
        wasInProgress: false,
    });
    const [viewer, setViewer] = useState<{ matchId: string | undefined; mode: '3d' | '2d'; failed: boolean }>(() => ({
        matchId,
        mode: typeof navigator !== 'undefined' && /jsdom/i.test(navigator.userAgent) ? '2d' : '3d',
        failed: false,
    }));
    const viewMode = viewer.matchId === matchId ? viewer.mode : '3d';
    const rendererFailed = viewer.matchId === matchId && viewer.failed;
    const setViewMode = (mode: '3d' | '2d') => setViewer({ matchId, mode, failed: false });

    const reducedMotion = usePrefersReducedMotion();

    const frame = live.matchId === matchId ? live.frame : null;
    const events = feed.matchId === matchId ? feed.entries : [];

    useEffect(() => {
        if (!matchId) return;

        // The dev proxy buffers the response, so the stream goes straight to the API.
        const unsubscribe = createSSE<MatchEventFrame>(
            `${API_ORIGIN}${matchApi.streamUrl(matchId)}`,
            (next) => {
                setLive((current) => ({
                    matchId,
                    frame: next,
                    previous: current.matchId === matchId && next.kind === 'turn' &&
                        current.frame?.turnNumber === next.turnNumber - 1 ? current.frame : null,
                }));
                setLiveTurns(current => current.at(-1)?.turnNumber === next.turnNumber
                    ? (next.kind === 'turn' ? [...current.slice(0, -1), next] : current)
                    : [...current, next]);
                setFeed((previous) => ({
                    matchId,
                    entries: [
                        ...next.events
                            .filter((event) => event.eventType !== 'SquareAttacked')
                            .map((event, index) => ({
                                id: `${next.turnNumber}-${index}`,
                                turnNumber: next.turnNumber,
                                event,
                            }))
                            .reverse(),
                        ...(previous.matchId === matchId ? previous.entries : []),
                    ].slice(0, MATCH_FEED_LIMIT),
                }));
            },
        );

        return unsubscribe;
    }, [matchId]);

    // The stream is the live source and the poll is the fallback. The newer snapshot
    // wins, so a stream that stops delivering hands the board back to the poll
    // instead of freezing it on the last frame.
    const latestState = newerState(frame?.state, data);
    const livePreviousState = live.matchId === matchId && live.previous?.turnNumber === (frame?.turnNumber ?? 0) - 1
        ? live.previous.state
        : frame && data && frame.turnNumber === data.turnNumber + 1 ? data : undefined;
    const onRendererError = useCallback(() => setViewer((previous) => ({ ...previous, matchId, failed: true, mode: '2d' })), [matchId]);
    const finished = latestState?.status === 'Finished';
    const archived = finished || latestState?.status === 'Interrupted';
    const showResultSplash = cursor === undefined && finished && observedProgress.matchId === matchId && observedProgress.wasInProgress;

    useEffect(() => {
        if (!archived || !matchId) return;
        if (!autoPlayReplay) onMatchEnded?.(matchId);
        if (observedProgress.wasInProgress) onLiveMatchEnded?.(matchId);
    }, [archived, matchId, autoPlayReplay, observedProgress.wasInProgress, onMatchEnded, onLiveMatchEnded]);

    if (matchId && latestState?.status === 'InProgress' && !observedProgress.wasInProgress) {
        setObservedProgress({ matchId, wasInProgress: true });
    }

    const history = useQuery({
        queryKey: ['match', matchId, 'history'],
        queryFn: () => matchApi.getHistory(matchId ?? ''),
        enabled: Boolean(matchId) && Boolean(latestState),
        retry: false,
        // The final SSE frame may arrive before its database write completes.
        refetchInterval: (query) => query.state.status !== 'error' &&
            (finished || (!archived && (frame?.turnNumber ?? 0) < (latestState?.turnNumber ?? 0))) &&
            (query.state.data?.at(-1)?.turnNumber ?? 0) < (latestState?.turnNumber ?? 0) ? 2_000 : false,
    });

    const finalIndex = archived ? (history.data?.length ?? 0) - 1 : -1;
    const [autoStarted, setAutoStarted] = useState(false);
    useEffect(() => {
        if (!autoPlayReplay || !archived || autoStarted || !matchId || (!history.isSuccess && !history.isError)) return;
        const timer = window.setTimeout(() => {
            setAutoStarted(true);
            if (finalIndex > 0) {
                setCursor(0);
                setPlaying(true);
            } else {
                onMatchEnded?.(matchId);
            }
        }, 0);
        return () => window.clearTimeout(timer);
    }, [autoPlayReplay, archived, autoStarted, history.isSuccess, history.isError, finalIndex, matchId, onMatchEnded]);

    const visibleIndex = Math.min(cursor ?? finalIndex, finalIndex);
    const replayFrame = cursor === undefined ? undefined : history.data?.[visibleIndex];
    const state: MatchState | undefined = replayFrame?.state ?? latestState;
    const { traces, bloodstains } = useMemo(() => {
        const frames = new Map(liveTurns.map(frame => [frame.turnNumber, frame]));
        for (const turn of history.data ?? []) frames.set(turn.turnNumber, turn);
        const turns = [...frames.values()].filter(frame => frame.turnNumber <= (state?.turnNumber ?? 0))
            .sort((a, b) => a.turnNumber - b.turnNumber);
        const hits = new Map<number, Position>();
        for (const turn of turns) {
            for (const { eventType, position } of turn.events) {
                if (eventType !== 'FighterDamaged' || !position) continue;
                const { x, y } = position;
                if (x >= 0 && y >= 0 && x < BOARD_SIZE && y < BOARD_SIZE) hits.set(y * BOARD_SIZE + x, position);
            }
        }
        return { traces: movementTraces(turns, state?.turnNumber ?? 0), bloodstains: [...hits.values()] };
    }, [history.data, liveTurns, state?.turnNumber]);
    const previousState = replayFrame
        ? sequential && visibleIndex > 0 && history.data?.[visibleIndex - 1]?.turnNumber === replayFrame.turnNumber - 1
            ? history.data[visibleIndex - 1]?.state : undefined
        : livePreviousState;

    useEffect(() => {
        if (!playing || cursor === undefined || cursor >= finalIndex) return;
        const timer = window.setTimeout(() => {
            setSequential(true);
            setCursor(cursor + 1);
            if (cursor + 1 === finalIndex) {
                setPlaying(false);
                if (autoPlayReplay && matchId) onMatchEnded?.(matchId);
            }
        }, 500 / speed);
        return () => window.clearTimeout(timer);
    }, [cursor, finalIndex, playing, speed, autoPlayReplay, matchId, onMatchEnded]);

    const seek = (index: number) => {
        setPlaying(false);
        setSequential(false);
        setCursor(index);
    };

    const historyEvents = history.data?.slice(0, visibleIndex + 1).flatMap((turn) =>
        turn.events.filter((event) => event.eventType !== 'SquareAttacked').map((event, index) => ({
            id: `${turn.turnNumber}-${index}`,
            turnNumber: turn.turnNumber,
            event,
        })),
    ).reverse();

    const historyFrame = history.data?.at(-1);
    const boardFrame = replayFrame ?? (frame?.turnNumber === state?.turnNumber && frame?.kind === 'turn'
        ? frame
        : historyFrame?.turnNumber === state?.turnNumber ? historyFrame : undefined);
    const attackedSquares = boardFrame?.events.flatMap((event) =>
        event.eventType === 'SquareAttacked' && event.position
            ? [{ ...event.position, attackerId: event.subjectId }]
            : [],
    );
    const bonusEffects = state && boardFrame ? getBonusEffects(state, boardFrame.events, previousState) : [];

    if (!state && fullscreen) {
        return <div className="fixed inset-0 z-50 grid place-items-center bg-slate-950 text-white">
            <p role="status">{isLoading ? 'Loading the match…' : 'This match could not be loaded.'}</p>
            <button type="button" className="absolute right-4 top-4 rounded bg-slate-800 px-3 py-2"
                onClick={onToggleFullscreen}>Exit fullscreen</button>
        </div>;
    }

    if (isLoading && !state) {
        return <p className="text-sm text-slate-500">Loading the match…</p>;
    }

    if (!state) {
        return (
            <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-8">
                <p className="text-sm text-rose-600">This match could not be loaded.</p>
                {!embedded && <WatchBackLink className="text-sm text-blue-700 underline" />}
            </section>
        );
    }

    return (
        <div className={embedded ? 'mt-4 w-full text-left' : 'mx-auto max-w-[1600px] px-3 py-4 sm:px-6 sm:py-8'}>
            <header className="mb-4 flex flex-col items-start gap-2 sm:mb-6 sm:flex-row sm:items-center sm:justify-between sm:gap-4">
                <div>
                    <h1 className="text-xl font-semibold text-slate-900 wrap-anywhere">
                        {matchFighters(state).map(fighter => fighter.name).join(' vs ')}
                    </h1>
                    <p className="text-sm text-slate-500">
                        Turn {state.turnNumber} · {state.status === 'InProgress' ? 'Live' : state.status}
                    </p>
                </div>
                {!embedded && <WatchBackLink className="shrink-0 text-sm text-blue-700 underline" />}
            </header>

            {finished && latestState && <p className="mb-3 font-semibold text-slate-800">
                {matchWinner(latestState)?.name ? `${matchWinner(latestState).name} won` :
                    latestState.winner === 'Draw' ? 'Draw' : 'Match finished'}
            </p>}
            <div className={fullscreen ? 'fixed inset-x-4 top-3 z-[51] mx-auto max-w-3xl' : 'mb-4'}>
                <MatchHud state={state} />
            </div>
            <div className="grid grid-cols-1 gap-4 sm:gap-6 lg:grid-cols-[minmax(0,640px)_minmax(320px,1fr)]">
                <div className="min-w-0">
                    <div className={fullscreen
                        ? 'fixed inset-0 z-50 flex items-center justify-center bg-slate-950 p-3 sm:p-6'
                        : 'relative mx-auto w-full max-w-[640px] self-start overflow-hidden rounded-lg isolate '}>
                        {!fullscreen && <div className="mb-2 flex justify-end gap-1" role="group" aria-label="Battlefield view">
                            <button type="button" aria-pressed={viewMode === '3d'} onClick={() => setViewMode('3d')}
                                disabled={rendererFailed} className="rounded px-3 py-1 text-xs font-semibold text-slate-700 ring-1 ring-slate-300 disabled:opacity-50">3D</button>
                            <button type="button" aria-pressed={viewMode === '2d'} onClick={() => setViewMode('2d')}
                                className="rounded px-3 py-1 text-xs font-semibold text-slate-700 ring-1 ring-slate-300">2D</button>
                        </div>}
                        {viewMode === '3d' && !rendererFailed ? (
                            <Suspense fallback={<p className="grid aspect-square place-items-center rounded-lg bg-slate-950 text-sm text-white">Loading 3D battlefield…</p>}>
                                <MatchScene
                                    state={state}
                                    previousState={previousState}
                                    attackedSquares={attackedSquares ?? []}
                                    traces={traces}
                                    bloodstains={bloodstains}
                                    events={boardFrame?.events ?? []}
                                    bonusEffects={bonusEffects}
                                    reducedMotion={reducedMotion}
                                    onRendererError={onRendererError}
                                    fullscreen={fullscreen}
                                    onToggleFullscreen={onToggleFullscreen}
                                />
                            </Suspense>
                        ) : (
                            <>
                                {fullscreen && <button type="button"
                                    className="absolute right-4 top-4 z-10 rounded bg-slate-800 px-3 py-2 text-white"
                                    onClick={onToggleFullscreen}>Exit fullscreen</button>}
                                {rendererFailed && <p className="mb-2 text-xs text-slate-500">3D rendering is unavailable on this device. The 2D board is shown.</p>}
                                <div className={fullscreen ? 'aspect-square h-[min(90vh,90vw)] w-[min(90vh,90vw)]' : 'w-full'}>
                                    <Board state={state} traces={traces} bloodstains={bloodstains} attackedSquares={attackedSquares} bonusEffects={bonusEffects} />
                                </div>
                            </>
                        )}
                        {showResultSplash && <MatchResultSplash state={state} embedded={embedded} />}
                    </div>
                {finalIndex >= 0 && (
                    <div className="mt-3 flex flex-wrap items-center gap-3 rounded-lg border border-slate-200 bg-white p-3 text-sm [&_button]:rounded [&_button]:border [&_button]:border-slate-300 [&_button]:px-2 [&_button]:py-1 [&_button:disabled]:opacity-50" role="group" aria-label="Replay controls">
                        <span className="font-semibold">Replay</span>
                        <button type="button" disabled={finalIndex < 1} onClick={() => {
                            if (playing) { setPlaying(false); return; }
                            if (cursor === undefined || visibleIndex === finalIndex) {
                                setSequential(false);
                                setCursor(0);
                            }
                            setPlaying(true);
                        }}>{playing ? 'Pause' : 'Play'}</button>
                        <button type="button" onClick={() => seek(0)}>Restart</button>
                        <button type="button" disabled={visibleIndex <= 0} onClick={() => seek(visibleIndex - 1)}>Previous turn</button>
                        <button type="button" disabled={visibleIndex >= finalIndex} onClick={() => seek(visibleIndex + 1)}>Next turn</button>
                        <input type="range" aria-label="Replay turn" aria-valuetext={`Turn ${history.data?.[visibleIndex]?.turnNumber}`}
                            min={0} max={finalIndex} value={visibleIndex} onChange={(event) => seek(Number(event.target.value))} />
                        <label>Speed <select value={speed} onChange={(event) => setSpeed(Number(event.target.value))}>
                            <option value={0.5}>0.5×</option><option value={1}>1×</option><option value={2}>2×</option>
                        </select></label>
                    </div>
                )}
                </div>
                <div className="min-w-0 space-y-4 lg:col-start-2 lg:row-start-1">
                    {archived && history.isLoading && <p className="text-sm text-slate-500">Loading match history…</p>}
                    {archived && history.isError && (
                        <p className="text-sm text-rose-600">
                            Match history could not be loaded.{' '}
                            <button type="button" aria-label="Retry" className="underline" onClick={() => void history.refetch()}>Retry</button>
                        </p>
                    )}
                    {archived && history.isSuccess && finalIndex < 0 && <p>No recorded turns.</p>}
                    {latestState?.status === 'Interrupted' && <p>Interrupted match · recorded turns only</p>}
                    {finished && history.isSuccess && historyFrame && historyFrame.turnNumber < latestState.turnNumber &&
                        <p>Incomplete replay · recorded turns only</p>}
                    <EventFeed events={archived && historyEvents ? historyEvents : events} />
                </div>
            </div>
        </div>
    );
}

function MatchResultSplash({ state, embedded }: { state: MatchState; embedded: boolean }) {
    const winner = state.winner === 'Fighter1' ? state.fighter1 :
        state.winner === 'Fighter2' ? state.fighter2 : null;
    const loser = winner === state.fighter1 ? state.fighter2 :
        winner === state.fighter2 ? state.fighter1 : null;

    return (
        <div
            data-testid="match-result-splash"
            role="status"
            className="absolute inset-0 z-20 flex overflow-y-auto rounded-lg bg-slate-950/85 p-2 text-center sm:p-4"
        >
            <section className="m-auto w-full rounded-2xl border border-amber-300/50 bg-slate-900 p-3 text-white shadow-2xl wrap-anywhere sm:p-6">
                <p className="text-sm font-semibold uppercase tracking-[0.3em] text-amber-300">Match complete</p>
                {state.fighters ? (
                    <>
                        <h2 className="mt-2 text-2xl font-black">{matchWinner(state)?.name ? `${matchWinner(state).name} wins!` : 'Draw!'}</h2>
                        <ol className="mt-4 grid grid-cols-2 gap-2">
                            {[...(state.placements ?? [])].sort((first, second) => first.place - second.place).map(placement =>
                                <li key={placement.fighterId}>#{placement.place} {matchFighters(state).find(fighter => fighter.id === placement.fighterId)?.name}</li>)}
                        </ol>
                    </>
                ) : state.winner === 'Draw' ? (
                    <>
                        <h2 className="mt-2 text-2xl font-black sm:mt-4 sm:text-4xl">Draw!</h2>
                        <p className="mt-3 text-lg text-slate-200">{state.fighter1.name} and {state.fighter2.name} fought to a draw.</p>
                    </>
                ) : winner && loser ? (
                    <>
                        <h2 className="mt-2 text-2xl font-black sm:mt-4 sm:text-4xl">{winner.name} wins!</h2>
                        <div className="mt-3 grid grid-cols-2 gap-2 sm:mt-6 sm:gap-4">
                            <div className="flex flex-col items-center rounded-xl bg-emerald-400/10 p-3 sm:p-4">
                                <FighterAvatar name={winner.name} avatarUrl={state.winner === 'Fighter1' ? state.fighter1AvatarUrl : state.fighter2AvatarUrl} />
                                <p className="text-xs font-semibold uppercase tracking-widest text-emerald-300">Winner</p>
                                <p className="mt-2 text-lg font-bold">{winner.name}</p>
                            </div>
                            <div className="flex flex-col items-center rounded-xl bg-rose-400/10 p-3 sm:p-4">
                                <FighterAvatar name={loser.name} avatarUrl={state.winner === 'Fighter1' ? state.fighter2AvatarUrl : state.fighter1AvatarUrl} />
                                <p className="text-xs font-semibold uppercase tracking-widest text-rose-300">Loser</p>
                                <p className="mt-2 text-lg font-bold">{loser.name}</p>
                            </div>
                        </div>
                    </>
                ) : (
                    <h2 className="mt-2 text-2xl font-black sm:mt-4 sm:text-4xl">Match finished</h2>
                )}
                {!embedded && <WatchBackLink className="mt-3 inline-block sm:mt-6 text-sm text-amber-200 underline" />}
            </section>
        </div>
    );
}

function FighterAvatar({ name, avatarUrl }: { name: string; avatarUrl?: string | null }) {
    return avatarUrl ? (
        <img src={avatarUrl} alt={`${name}'s avatar`} className="mb-2 h-14 w-14 rounded-full object-cover sm:h-20 sm:w-20" />
    ) : (
        <span aria-hidden="true" className="mb-2 flex h-14 w-14 items-center justify-center rounded-full bg-slate-700 text-xl font-bold text-white sm:h-20 sm:w-20">
            {name.charAt(0).toUpperCase()}
        </span>
    );
}

/**
 * The snapshot the board shows: whichever source is further along. The stream
 * usually wins, but when it stops delivering the poll takes over.
 */
function newerState(live: MatchState | undefined, polled: MatchState | undefined): MatchState | undefined {
    if (!live) {
        return polled;
    }

    if (!polled) {
        return live;
    }

    return polled.turnNumber > live.turnNumber ||
        (polled.turnNumber === live.turnNumber && ['Finished', 'Interrupted'].includes(polled.status)) ? polled : live;
}

function usePrefersReducedMotion(): boolean {
    const [reducedMotion, setReducedMotion] = useState(() =>
        typeof window !== 'undefined' && typeof window.matchMedia === 'function' &&
        window.matchMedia('(prefers-reduced-motion: reduce)').matches,
    );

    useEffect(() => {
        if (typeof window.matchMedia !== 'function') return;
        const media = window.matchMedia('(prefers-reduced-motion: reduce)');
        const update = () => setReducedMotion(media.matches);
        update();
        media.addEventListener('change', update);
        return () => media.removeEventListener('change', update);
    }, []);

    return reducedMotion;
}
