import type { LobbyPlayer } from '@/entities/lobby';

export const MAX_VISIBLE = 15;

export function recentOnlinePlayers(items: LobbyPlayer[]): LobbyPlayer[] {
    return [...items]
        .sort((a, b) => Date.parse(b.lastActive) - Date.parse(a.lastActive))
        .slice(0, MAX_VISIBLE);
}
