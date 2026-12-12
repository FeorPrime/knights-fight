import { WatchBackLink } from '@/shared/ui/WatchLink';
import { useEffect, useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { matchQueue, useLiveMatches } from '@/entities/match';
import { useTranslation } from '@/shared/lib/i18n';
import { QueueFilter } from '@/widgets/current-matches';
import { MatchView } from '@/widgets/match';

const filterClass = 'rounded-md border border-slate-300 bg-white px-3 py-2';

export function RandomWatchPage() {
    const { t } = useTranslation();
    const location = useLocation();
    const [search, setSearch] = useSearchParams();
    const kind = search.get('kind') === 'replay' ? 'replay' : 'live';
    const player = search.get('player') ?? '';
    const queue = search.get('queue') ?? '';
    const filter = (key: string, value: string) => {
        const next = new URLSearchParams(search);
        if (value) next.set(key, value);
        else next.delete(key);
        setSearch(next, { replace: true, state: location.state });
    };

    return <main>
        <header className="mx-auto max-w-7xl space-y-3 px-4 py-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
                <h1 className="text-xl font-semibold">{t('Watch random', 'Случайный матч')}</h1>
                <WatchBackLink className="text-sm text-indigo-700 underline" />
            </div>
            <div className="flex flex-wrap items-end gap-3 text-sm">
                <label className="grid gap-1 font-medium">
                    {t('Match kind', 'Вид матча')}
                    <select className={filterClass} value={kind} onChange={event => filter('kind', event.currentTarget.value)}>
                        <option value="live">{t('Live matches', 'Прямые трансляции')}</option>
                        <option value="replay">{t('Replays', 'Повторы')}</option>
                    </select>
                </label>
                <label className="grid gap-1 font-medium">
                    {t('Player name', 'Имя участника')}
                    <input type="search" className={filterClass} value={player}
                        onChange={event => filter('player', event.currentTarget.value)} />
                </label>
                <QueueFilter className={filterClass} value={queue} onChange={value => filter('queue', value)} />
            </div>
        </header>
        <RandomBroadcast key={JSON.stringify([kind, player.trim().toLowerCase(), queue])}
            replay={kind === 'replay'} player={player.trim().toLowerCase()} queue={queue} />
    </main>;
}

function RandomBroadcast({ replay, player, queue }: { replay: boolean; player: string; queue: string }) {
    const { t } = useTranslation();
    const { matches, allMatches, isError, refetch } = useLiveMatches();
    const [matchId, setMatchId] = useState<string>();
    const [endedMatchId, setEndedMatchId] = useState<string>();
    const source = replay ? allMatches : matches;
    const [readyId, setReadyId] = useState<string>();

    useEffect(() => {
        if (!matchId || endedMatchId !== matchId) return;
        const timer = window.setTimeout(() => setReadyId(matchId), 5_000);
        return () => window.clearTimeout(timer);
    }, [matchId, endedMatchId]);

    useEffect(() => {
        if (matchId && readyId !== matchId) return;
        const candidates = source?.filter(match =>
            (!replay || match.status === 'Finished') && match.id !== matchId &&
            (!queue || matchQueue(match) === queue) &&
            (match.fighters?.map(fighter => fighter.name) ?? [match.challenger1, match.challenger2])
                .some(name => name.toLowerCase().includes(player)));
        if (!candidates?.length) return;
        const timer = window.setTimeout(() => {
            setMatchId(candidates[Math.floor(Math.random() * candidates.length)].id);
        }, 0);
        return () => window.clearTimeout(timer);
    }, [source, replay, queue, player, matchId, readyId]);

    return <>
        {(!matchId || endedMatchId === matchId) && <div className="mx-auto max-w-7xl px-4 text-sm">
            {isError && !source ? <p role="alert">{t('Couldn’t load matches.', 'Не удалось загрузить матчи.')}
                {' '}<button className="underline" onClick={() => void refetch()}>{t('Retry', 'Повторить')}</button>
            </p> : <p role="status">{replay
                ? t('Looking for a matching replay…', 'Поиск подходящего повтора…')
                : t('Waiting for a matching live match…', 'Ожидание подходящего матча…')}</p>}
        </div>}
        {matchId && <>
            <div className="mx-auto max-w-7xl px-4">
                <button type="button" className="text-sm text-indigo-700 underline" onClick={() => { setEndedMatchId(matchId); setReadyId(matchId); }}>
                    {t('Next random match', 'Следующий случайный матч')}
                </button>
            </div>
            <MatchView matchId={matchId} embedded autoPlayReplay={replay} onMatchEnded={setEndedMatchId} />
        </>}
    </>;
}
