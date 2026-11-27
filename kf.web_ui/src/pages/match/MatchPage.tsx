import { useParams } from 'react-router-dom';
import { MatchView } from '@/widgets/match';

export function MatchPage() {
    const { matchId } = useParams<{ matchId: string }>();
    return <main><MatchView matchId={matchId} /></main>;
}