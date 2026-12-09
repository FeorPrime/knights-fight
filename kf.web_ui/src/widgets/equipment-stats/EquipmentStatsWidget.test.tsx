import { act } from 'react';
import { createRoot, type Root } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { EquipmentStats } from '@/entities/equipment-stats';

const { getEquipmentStats } = vi.hoisted(() => ({ getEquipmentStats: vi.fn() }));

vi.mock('@/entities/equipment-stats', () => ({
    equipmentStatsApi: { getEquipmentStats },
}));

import { EquipmentStatsWidget } from './EquipmentStatsWidget';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

const stats: EquipmentStats = {
    weapons: [
        { itemName: 'Axe', appearances: 1, wins: 1, draws: 0, winRatePercent: 100 },
        { itemName: 'Sword', appearances: 3, wins: 1, draws: 1, winRatePercent: 33.33,
            trend: [
                { date: '2026-12-07', appearances: 3, winRatePercent: 33.33 },
                { date: '2026-12-08', appearances: 0, winRatePercent: null },
                { date: '2026-12-09', appearances: 2, winRatePercent: 0 },
            ] },
    ],
    offhandItems: [{ itemName: 'Shield', appearances: 2, wins: 1, draws: 0, winRatePercent: 50 }],
    bonuses: [{ itemName: 'Haste', appearances: 1, wins: 1, draws: 0, winRatePercent: 100 }],
};

const roots: Root[] = [];

async function renderWidget() {
    const container = document.createElement('div');
    document.body.appendChild(container);
    const root = createRoot(container);
    roots.push(root);
    const queryClient = new QueryClient({
        defaultOptions: { queries: { retry: false, gcTime: 0 } },
    });

    await act(async () => {
        root.render(
            <QueryClientProvider client={queryClient}>
                <EquipmentStatsWidget />
            </QueryClientProvider>,
        );
    });

    return container;
}

describe('EquipmentStatsWidget', () => {
    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        vi.useFakeTimers();
        getEquipmentStats.mockReset();
    });

    afterEach(() => {
        for (const root of roots.splice(0)) {
            act(() => root.unmount());
        }
        vi.useRealTimers();
        document.body.innerHTML = '';
    });

    it('shows a loading state while the response is pending', async () => {
        getEquipmentStats.mockReturnValue(new Promise(() => {}));
        const container = await renderWidget();

        expect(container.querySelector('[role="status"]')?.textContent).toContain('Loading');
    });

    it('renders win rates and sample counts for each category', async () => {
        getEquipmentStats.mockResolvedValue(stats);
        const container = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(getEquipmentStats).toHaveBeenCalledTimes(1);
        expect(container.textContent).toContain('Main Weapons');
        expect(container.textContent).toContain('Off-hand Items');
        expect(container.textContent).toContain('Collected Bonuses');
        expect(container.textContent).toContain('Sword');
        expect(container.textContent).toContain('33.33%');
        expect(container.textContent).toContain('Appearances');
        expect(container.textContent).toContain('Draws');
        const firstItem = () => container.querySelector('table[aria-label] tbody th')?.textContent;
        expect(firstItem()).toContain('Sword');
        expect(container.querySelector('details')?.open).toBe(false);
        const charts = container.querySelectorAll('figure');
        expect(charts[0]?.querySelector('path')?.getAttribute('d')).toContain('L');
        expect(charts[1]?.querySelector('path')?.getAttribute('d')).toMatch(/^M[^L]+M[^L]+$/);
        expect(charts[1]?.textContent).toContain('0%');

        const click = (label: string) => act(() => {
            Array.from(container.querySelectorAll('button')).find(button =>
                button.textContent?.includes(label))?.click();
        });
        click('Win rate');
        expect(firstItem()).toContain('Axe');
        click('Off-hand Items');
        expect(firstItem()).toContain('Shield');
        click('Collected Bonuses');
        expect(firstItem()).toContain('Haste');
        expect(getEquipmentStats).toHaveBeenCalledTimes(1);
    });

    it('shows an empty state when all categories have no observations', async () => {
        getEquipmentStats.mockResolvedValue({ weapons: [], offhandItems: [], bonuses: [] });
        const container = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(container.textContent).toContain('No completed match equipment statistics yet.');
    });

    it('allows the user to retry after a load error', async () => {
        getEquipmentStats.mockRejectedValueOnce(new Error('offline')).mockResolvedValueOnce(stats);
        const container = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });
        expect(container.querySelector('[role="alert"]')?.textContent).toContain('Couldn’t load');

        await act(async () => {
            container.querySelector('button')?.dispatchEvent(new MouseEvent('click', { bubbles: true }));
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(getEquipmentStats).toHaveBeenCalledTimes(2);
        expect(container.textContent).toContain('Sword');
    });
});
