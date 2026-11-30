import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { BattleNews } from '@/entities/news';

const { getFeed } = vi.hoisted(() => ({ getFeed: vi.fn() }));

// Keep the real battleHeadline — only the network boundary is mocked.
vi.mock('@/entities/news', async (importOriginal) => {
    const actual = await importOriginal<typeof import('@/entities/news')>();
    return { ...actual, newsApi: { getFeed } };
});

import { NewsWidget } from './NewsWidget';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

function makeBattle(id: number, outcome: BattleNews['outcome']): BattleNews {
    return {
        matchId: `match-${id}`,
        fighter1: 'Alice',
        fighter2: 'Bob',
        outcome,
        startedAt: new Date(Date.UTC(2026, 10, 30, 12, id)).toISOString(),
    };
}

async function renderWidget() {
    const container = document.createElement('div');
    document.body.appendChild(container);

    const root = createRoot(container);
    const queryClient = new QueryClient({
        defaultOptions: { queries: { retry: false, gcTime: 0 } },
    });

    await act(async () => {
        root.render(
            <QueryClientProvider client={queryClient}>
                <MemoryRouter>
                    <NewsWidget />
                </MemoryRouter>
            </QueryClientProvider>,
        );
    });

    return { container, root, queryClient };
}

describe('NewsWidget', () => {
    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        vi.useFakeTimers();
        getFeed.mockReset();
    });

    afterEach(() => {
        vi.useRealTimers();
        document.body.innerHTML = '';
    });

    it('renders the announcements from the text file', async () => {
        getFeed.mockResolvedValue([]);
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        const text = container.textContent ?? '';
        expect(text).toContain('Announcements');
        expect(text).toContain('The arena is open');
        expect(text).toContain('2026-11-30');
    });

    it('fetches the battle feed and renders who defeated who with a link to the match', async () => {
        getFeed.mockResolvedValue([makeBattle(1, 'fighter1'), makeBattle(2, 'fighter2')]);
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(getFeed).toHaveBeenCalledTimes(1);
        expect(getFeed).toHaveBeenCalledWith(20);

        const text = container.textContent ?? '';
        expect(text).toContain('Alice defeated Bob');
        expect(text).toContain('Bob defeated Alice');

        const hrefs = Array.from(container.querySelectorAll('a')).map((a) =>
            a.getAttribute('href'),
        );
        expect(hrefs).toContain('/match/match-1');
        expect(hrefs).toContain('/match/match-2');
    });

    it('renders a draw as a draw', async () => {
        getFeed.mockResolvedValue([makeBattle(3, 'draw')]);
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(container.textContent).toContain('Alice and Bob fought to a draw');
    });

    it('says so when no battles have finished yet', async () => {
        getFeed.mockResolvedValue([]);
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(container.textContent).toContain('No finished battles yet.');
    });

    it('shows an error message when the feed fails', async () => {
        getFeed.mockRejectedValue(new Error('offline'));
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(container.textContent).toContain("Couldn't load the battle feed.");
        // The static announcements still render when the feed is down.
        expect(container.textContent).toContain('The arena is open');
    });
});
