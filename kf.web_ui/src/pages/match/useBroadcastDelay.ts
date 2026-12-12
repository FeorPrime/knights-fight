import { useEffect, useState } from 'react';

export function useBroadcastDelay(matchId: string | undefined, endedMatchId: string | undefined) {
    const [readyId, setReadyId] = useState<string>();

    useEffect(() => {
        if (!matchId || endedMatchId !== matchId || readyId === matchId) return;
        const timer = window.setTimeout(() => setReadyId(matchId), 5_000);
        return () => window.clearTimeout(timer);
    }, [matchId, endedMatchId, readyId]);

    return { ready: Boolean(matchId && readyId === matchId), skipDelay: setReadyId };
}
