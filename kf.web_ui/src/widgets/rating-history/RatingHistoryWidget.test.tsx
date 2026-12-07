import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import { DailyRatingChart } from './RatingHistoryWidget';

describe('DailyRatingChart', () => {
    afterEach(() => { document.body.innerHTML = ''; });

    it('shows daily values and lets keyboard users select an earlier day', async () => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const container = document.createElement('div');
        document.body.appendChild(container);
        const root = createRoot(container);
        await act(async () => root.render(<DailyRatingChart points={[
            { date: '2026-12-05', rating: 1000, change: 0, games: 0 },
            { date: '2026-12-06', rating: 1016, change: 16, games: 1 },
            { date: '2026-12-07', rating: 1016, change: 0, games: 0 },
        ]} />));
        expect(container.querySelector('svg')?.getAttribute('aria-label')).toContain('UTC');
        expect(container.querySelector('[aria-live]')?.textContent).toContain('2026-12-07 UTC');
        const slider = container.querySelector('input')!;
        await act(async () => {
            Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!.call(slider, '1');
            slider.dispatchEvent(new Event('input', { bubbles: true }));
            slider.dispatchEvent(new Event('change', { bubbles: true }));
        });
        expect(container.querySelector('[aria-live]')?.textContent).toContain('2026-12-06 UTC');
        expect(container.querySelector('[aria-live]')?.textContent).toContain('+16');
        await act(async () => root.unmount());
    });

    it('handles an empty history without invalid SVG coordinates', async () => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(<DailyRatingChart points={[]} />));
        expect(container.textContent).toContain('No daily rating data');
        expect(container.querySelector('svg')).toBeNull();
        await act(async () => root.unmount());
    });
});
