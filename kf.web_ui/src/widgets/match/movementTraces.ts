import { BOARD_SIZE, matchFighters, type MatchEventFrame, type MatchState, type Position } from '@/entities/match';

export type MovementTrace = Position & { fighterId: string };

export function movementTraces(frames: readonly MatchEventFrame[], turn: number): MovementTrace[] {
    const squares = new Map<number, MovementTrace>();
    let previous: MatchState | undefined;
    for (const frame of frames) {
        if (frame.turnNumber > turn) break;
        for (const event of frame.events) {
            if (event.eventType !== 'Moved' || !event.subjectId || !event.position) continue;
            const { x, y } = event.position;
            const from = previous?.turnNumber === frame.turnNumber - 1
                ? matchFighters(previous).find(fighter => fighter.id === event.subjectId)?.position : undefined;
            const steps = event.value ?? 1;
            const distance = from ? Math.abs(x - from.x) + Math.abs(y - from.y) : 0;
            const length = from && (from.x === x || from.y === y) && distance === steps ? steps : 1;
            for (let offset = length - 1; offset >= 0; offset--) {
                const cellX = x - offset * Math.sign(x - (from?.x ?? x));
                const cellY = y - offset * Math.sign(y - (from?.y ?? y));
                if (cellX >= 0 && cellX < BOARD_SIZE && cellY >= 0 && cellY < BOARD_SIZE) {
                    squares.set(cellY * BOARD_SIZE + cellX, { x: cellX, y: cellY, fighterId: event.subjectId });
                }
            }
        }
        previous = frame.state;
    }
    return [...squares.values()];
}
