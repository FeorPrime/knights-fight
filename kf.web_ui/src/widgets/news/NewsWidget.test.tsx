import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { describe, expect, it, vi } from 'vitest';
import { NewsWidget } from './NewsWidget';

describe('NewsWidget', () => {
    it('shows recent changes before older announcements without loading battles', async () => {
        vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true);
        const container = document.createElement('div');
        const root = createRoot(container);

        try {
            await act(async () => root.render(<NewsWidget />));

            const text = container.textContent ?? '';
            const titles = Array.from(container.querySelectorAll('h3'), (item) => item.textContent);
            expect(text).toContain('Recent Changes');
            expect(titles.indexOf('A new look for watching matches')).toBeGreaterThanOrEqual(0);
            expect(titles).toContain('The arena is open');
            expect(titles.indexOf('A new look for watching matches')).toBeLessThan(titles.indexOf('The arena is open'));
            expect(text).not.toContain('Latest Battles');
        } finally {
            await act(async () => root.unmount());
            vi.unstubAllGlobals();
        }
    });
});
