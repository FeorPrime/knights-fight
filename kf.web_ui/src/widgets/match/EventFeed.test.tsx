import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { EventFeed, type MatchFeedEntry } from './EventFeed';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

const roots: ReturnType<typeof createRoot>[] = [];

async function renderFeed(events: MatchFeedEntry[]) {
    const container = document.createElement('div');
    document.body.appendChild(container);

    const root = createRoot(container);
    roots.push(root);

    await act(async () => {
        root.render(<EventFeed events={events} />);
    });

    return container;
}

describe('EventFeed', () => {
    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
    });

    afterEach(() => {
        for (const root of roots.splice(0)) {
            act(() => {
                root.unmount();
            });
        }
        document.body.innerHTML = '';
    });

    it('lists the events with their turn number and description', async () => {
        const container = await renderFeed([
            {
                turnNumber: 12,
                event: {
                    eventType: 'Moved',
                    description: 'Alice moved to (2, 1)',
                    subjectId: 'Alice',
                    position: { x: 2, y: 1 },
                    value: 1,
                },
            },
            {
                turnNumber: 11,
                event: {
                    eventType: 'FighterDamaged',
                    description: 'Bob took 1 damage from Alice',
                    subjectId: 'Bob',
                    position: null,
                    value: 1,
                },
            },
        ]);

        expect(container.textContent).toContain('Turn 12');
        expect(container.textContent).toContain('Alice moved to (2, 1)');
        expect(container.textContent).toContain('Turn 11');
        expect(container.textContent).toContain('Bob took 1 damage from Alice');
    });

    it('lists the newest event first', async () => {
        const container = await renderFeed([
            {
                turnNumber: 12,
                event: { eventType: 'Moved', description: 'Alice moved to (2, 1)' },
            },
            {
                turnNumber: 11,
                event: { eventType: 'FighterDamaged', description: 'Bob took 1 damage from Alice' },
            },
        ]);

        const newest = container.textContent?.indexOf('Alice moved to (2, 1)') ?? -1;
        const oldest = container.textContent?.indexOf('Bob took 1 damage from Alice') ?? -1;

        expect(newest).toBeGreaterThanOrEqual(0);
        expect(oldest).toBeGreaterThan(newest);
    });

    it('says so when nothing happened yet', async () => {
        const container = await renderFeed([]);

        expect(container.textContent).toContain('No events yet');
    });
});
