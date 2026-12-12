import { useQuery } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { API_ORIGIN } from '@/shared/api/client';
import { createSSE } from '@/shared/lib/sse';
import { matchApi } from './api';
import type { MatchSummary } from './model';

export function useLiveMatches() {
    const [snapshot, setSnapshot] = useState<MatchSummary[]>();
    const [interrupted, setInterrupted] = useState(false);
    const { data, isError, refetch } = useQuery({
        queryKey: ['matches'],
        queryFn: matchApi.getAll,
        staleTime: 10_000,
        refetchInterval: interrupted || snapshot === undefined ? 5_000 : false,
    });

    useEffect(() => createSSE<MatchSummary[]>(API_ORIGIN + matchApi.liveStreamUrl(), (matches) => {
        setSnapshot(matches);
        setInterrupted(false);
        void refetch();
    }, () => setInterrupted(true)), [refetch]);

    const liveSource = interrupted ? data ?? snapshot : snapshot ?? data;
    const matches = useMemo(() => liveSource?.filter(match => match.status === 'InProgress'), [liveSource]);
    return { matches, allMatches: data, interrupted, isError, refetch };
}
