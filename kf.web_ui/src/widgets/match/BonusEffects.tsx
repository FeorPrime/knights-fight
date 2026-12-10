import { BOARD_SIZE } from '@/entities/match';
import type { BonusEffect } from './getBonusEffects';
import './bonus-effects.css';

const visuals = {
    storm: { glyph: 'ϟ', color: '#a78bfa' },
    bolt: { glyph: '⚡︎', color: '#fbbf24' },
    ring: { glyph: '◯', color: '#22d3ee' },
    horse: { glyph: '♞', color: '#fb923c' },
    reverse: { glyph: '↶', color: '#e879f9' },
    heart: { glyph: '♥', color: '#4ade80' },
};

export function BonusEffects({ effects }: { effects: readonly BonusEffect[] }) {
    return (
        <div aria-hidden="true" className="pointer-events-none absolute inset-0 z-20 overflow-hidden">
            {effects.map(({ kind, position }, index) => (
                <span
                    key={index}
                    className="bonus-effect"
                    data-bonus-effect={kind}
                    data-x={position.x}
                    data-y={position.y}
                    style={{
                        left: `${(position.x + 0.5) / BOARD_SIZE * 100}%`,
                        top: `${(position.y + 0.5) / BOARD_SIZE * 100}%`,
                        color: visuals[kind].color,
                    }}
                >
                    <span>{visuals[kind].glyph}</span>
                </span>
            ))}
        </div>
    );
}
