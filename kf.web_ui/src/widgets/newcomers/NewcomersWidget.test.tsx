import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useViewStore } from '@/app/model/viewStore';
import type { LobbyPlayer, LobbyStatus } from '@/entities/lobby';

const { list } = vi.hoisted(() => ({ list: vi.fn() }));
vi.mock('@/entities/lobby', () => ({ lobbyApi: { getStatus: list } }));

import { NewcomersWidget } from './NewcomersWidget';
import { recentOnlinePlayers, MAX_VISIBLE } from './filter';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

function makeChallenger(id: number, minutesAgo: number): LobbyPlayer {
    const registeredAt = new Date(Date.now() - minutesAgo * 60 * 1000).toISOString();
    return {
        name: `Knight_${id}`,
        lastActive: registeredAt,
        isReady: false,
        status: 'unready',
        readySince: null,
        avatarUrl: null,
    };
}

function makePage(items: LobbyPlayer[]): LobbyStatus {
    return {
        players: items,
        waitingCount: items.length,
        queue: items.map((item) => item.name),
    };
}

/**
 * The names of the rendered list items.
 *
 * The name of an item is read from the name element itself and never from the
 * concatenated text of the panel: the item renders the name and the time in two
 * sibling elements, so the text of the item named `Knight_1` is `Knight_1`
 * followed by the time — and in the 5 o'clock hour the time starts with a `5`,
 * which makes the text read `Knight_15:38:09 AM`. A test that looks at the
 * concatenated text sees the name of a challenger that is not there.
 */
function namesOf(container: HTMLElement): string[] {
    return Array.from(container.querySelectorAll('[data-name]')).map((element) =>
        (element.textContent ?? '').trim(),
    );
}

const cleanups: (() => void)[] = [];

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
                <NewcomersWidget />
            </QueryClientProvider>,
        );
    });

    cleanups.push(() => { root.unmount(); queryClient.clear(); });
    return { container, root, queryClient };
}

/**
 * jsdom has no matchMedia. Installing a mobile-matching one flips the widget
 * into its phone layout; deleting it restores the default (desktop) behavior.
 */
function installMobileMatchMedia() {
    window.matchMedia = ((query: string) => ({
        matches: query === '(max-width: 767px)',
        media: query,
        onchange: null,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
        addListener: () => undefined,
        removeListener: () => undefined,
        dispatchEvent: () => false,
    })) as unknown as typeof window.matchMedia;
}

function uninstallMatchMedia() {
    delete (window as unknown as { matchMedia?: unknown }).matchMedia;
}

describe('recentOnlinePlayers', () => {
    it('sorts by latest activity and caps the online list at 15', () => {
        const players = Array.from({ length: 20 }, (_, i) => makeChallenger(i, 20 - i));
        expect(recentOnlinePlayers(players)).toHaveLength(MAX_VISIBLE);
        expect(recentOnlinePlayers(players)[0].name).toBe('Knight_19');
        expect(players[0].name).toBe('Knight_0');
    });
});

describe('NewcomersWidget', () => {

    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        vi.useFakeTimers();
        // The store is module-global — a previous test may have hidden the panel.
        useViewStore.setState({ newcomersOpen: true });
        list.mockReset();

    });

    afterEach(() => {
        act(() => { cleanups.splice(0).forEach((cleanup) => cleanup()); });
        vi.useRealTimers();
        uninstallMatchMedia();
        document.body.innerHTML = '';
    });

    it('fetches online lobby players on mount', async () => {
        list.mockResolvedValue(makePage([]));
        await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(list).toHaveBeenCalledTimes(1);
        expect(list).toHaveBeenCalledWith();
    });

    it('includes online players regardless of registration age', async () => {
        const fresh1 = makeChallenger(1, 2); // 2 min ago
        const fresh2 = makeChallenger(2, 10); // 10 min ago
        const expired = makeChallenger(3, 16); // 16 min ago

        list.mockResolvedValue(makePage([fresh1, fresh2, expired]));
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        const listItems = container.querySelectorAll('li');
        expect(listItems).toHaveLength(3);
        expect(namesOf(container)).toEqual(['Knight_1', 'Knight_2', 'Knight_3']);
    });

    it('shows an empty state when nobody is online', async () => {
        list.mockResolvedValue(makePage([]));
        const { container } = await renderWidget();
        await act(async () => { await vi.advanceTimersByTimeAsync(0); });
        expect(container.textContent).toContain('No players online.');
    });

    it('limits display to at most 15 newcomers when more than 15 exist', async () => {
        const challengers = Array.from({ length: 20 }, (_, i) => makeChallenger(i + 1, 1));
        list.mockResolvedValue(makePage(challengers));

        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        const listItems = container.querySelectorAll('li');
        expect(listItems).toHaveLength(15);
    });

    it('removes offline players on the next refresh', async () => {
        list.mockResolvedValueOnce(makePage([makeChallenger(1, 0)]))
            .mockResolvedValue(makePage([]));
        const { container } = await renderWidget();
        await act(async () => { await vi.advanceTimersByTimeAsync(0); });
        expect(namesOf(container)).toEqual(['Knight_1']);
        await act(async () => { await vi.advanceTimersByTimeAsync(5_010); });
        expect(namesOf(container)).toEqual([]);
    });

    it('hides the panel when the hide button is clicked and pops it back from the chip', async () => {
        list.mockResolvedValue(makePage([]));
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        const panel = container.querySelector('aside[aria-label="Online players"]');
        expect(panel).not.toBeNull();
        expect(panel?.className).toContain('translate-x-0');

        await act(async () => {
            container.querySelector<HTMLButtonElement>('[aria-label="Hide online players"]')?.click();
        });

        expect(panel?.className).toContain('translate-x-full');
        expect(panel?.getAttribute('aria-hidden')).toBe('true');
        const chip = container.querySelector('[aria-label="Show online players"]');
        expect(chip).not.toBeNull();

        await act(async () => {
            (chip as HTMLButtonElement)?.click();
        });

        expect(panel?.className).toContain('translate-x-0');
        expect(container.querySelector('[aria-label="Show online players"]')).toBeNull();
    });

    it('starts collapsed on mobile and opens a slide-over from the floating button', async () => {
        installMobileMatchMedia();
        list.mockResolvedValue(makePage([makeChallenger(1, 1)]));
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        // Nothing covers the page: no dialog and no permanent panel — only the FAB.
        expect(container.querySelector('[role="dialog"]')).toBeNull();
        expect(container.querySelector('aside')).toBeNull();
        const fab = container.querySelector('[aria-label="Show online players"]');
        expect(fab).not.toBeNull();

        await act(async () => {
            (fab as HTMLButtonElement)?.click();
        });

        const dialog = container.querySelector('[role="dialog"]');
        expect(dialog).not.toBeNull();
        expect(namesOf(container)).toContain('Knight_1');

        // The backdrop (the aside's previous sibling) closes the slide-over again.
        await act(async () => {
            (dialog?.previousElementSibling as HTMLElement)?.click();
        });
        expect(container.querySelector('[role="dialog"]')).toBeNull();
        expect(container.querySelector('[aria-label="Show online players"]')).not.toBeNull();
    });
});
