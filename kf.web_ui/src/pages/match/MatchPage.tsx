import { WatchBackLink } from '@/shared/ui/WatchLink';
import { useEffect, useState } from 'react';
import { Link, useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useLiveMatches } from '@/entities/match';
import { useTranslation } from '@/shared/lib/i18n';
import { MatchView } from '@/widgets/match';
import { useBroadcastDelay } from './useBroadcastDelay';

export function MatchPage() {
    const { matchId } = useParams<{ matchId: string }>();
    return <LiveMatch key={matchId} matchId={matchId} />;
}

function LiveMatch({ matchId }: { matchId?: string }) {
    const [endedMatchId, setEndedMatchId] = useState<string>();
    const { ready } = useBroadcastDelay(matchId, endedMatchId);

    return <main>
        {ready && matchId && <NextLiveMatch matchId={matchId} />}
        <MatchView matchId={matchId} onLiveMatchEnded={setEndedMatchId} />
    </main>;
}

function NextLiveMatch({ matchId }: { matchId: string }) {
    const { t } = useTranslation();
    const { matches, isError, refetch } = useLiveMatches();
    const { state } = useLocation();
    const navigate = useNavigate();
    const nextId = matches?.find(match => match.id !== matchId)?.id;

    useEffect(() => {
        if (nextId) void navigate(`/match/${nextId}`, { replace: true, state });
    }, [nextId, navigate, state]);

    return <div className="mx-auto max-w-7xl px-4 pt-3 text-sm">
        {isError && !matches ? <p role="alert">{t('Couldn’t load live matches.', 'Не удалось загрузить матчи.')}
            {' '}<button className="underline" onClick={() => void refetch()}>{t('Retry', 'Повторить')}</button>
        </p> : <p role="status">{t('Waiting for another live match…', 'Ожидание следующего матча…')}</p>}
    </div>;
}

export function ChallengerWatchPage() {
    const [search] = useSearchParams();
    const name = search.get('name');
    return name ? <ChallengerBroadcast key={name} name={name} /> : <Link to="/">Watch matches</Link>;
}

function ChallengerBroadcast({ name }: { name: string }) {
    const { t } = useTranslation();
    const { matches, isError, refetch } = useLiveMatches();
    const [matchId, setMatchId] = useState<string>();
    const [endedMatchId, setEndedMatchId] = useState<string>();
    const { ready } = useBroadcastDelay(matchId, endedMatchId);
    const nextMatchId = matches?.find(match => match.id !== endedMatchId &&
        (match.fighters?.some(fighter => fighter.name === name) ??
            (match.challenger1 === name || match.challenger2 === name)))?.id;

    if ((!matchId || ready) && nextMatchId) {
        setMatchId(nextMatchId);
    }

    const waiting = !matchId || matchId === endedMatchId;
    return <main>
        <header className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-2 px-4 py-3">
            <h1 className="text-lg font-semibold">{t('Watching', 'Смотрим матчи')} {name}</h1>
            <WatchBackLink className="text-indigo-700 underline" />
            {waiting && (isError && !matches ? <p role="alert" className="w-full">
                {t('Couldn’t load live matches.', 'Не удалось загрузить матчи.')}
                {' '}<button className="underline" onClick={() => void refetch()}>{t('Retry', 'Повторить')}</button>
            </p> : <p role="status" className="w-full">
                {t('Waiting for their next live match…', 'Ожидание следующего матча участника…')}
            </p>)}
        </header>
        {matchId && <MatchView matchId={matchId} embedded onMatchEnded={setEndedMatchId} />}
    </main>;
}
