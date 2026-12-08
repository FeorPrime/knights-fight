import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { expect, it, vi } from 'vitest';
import { ThemeSelect } from './ThemeSelect';

it('defaults to system, saves explicit choices, and can return to system', async () => {
    vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true);
    const container = document.createElement('div');
    let root = createRoot(container);
    try {
        await act(() => root.render(<ThemeSelect />));
        const select = container.querySelector('select')!;
        expect(select.value).toBe('system');
        select.value = 'dark';
        await act(() => select.dispatchEvent(new Event('change', { bubbles: true })));
        expect(document.documentElement.dataset.theme).toBe('dark');
        await act(() => root.unmount());
        root = createRoot(container);
        await act(() => root.render(<ThemeSelect />));
        const restored = container.querySelector('select')!;
        expect(restored.value).toBe('dark');
        restored.value = 'light';
        await act(() => restored.dispatchEvent(new Event('change', { bubbles: true })));
        expect(document.documentElement.dataset.theme).toBe('light');
        restored.value = 'system';
        await act(() => restored.dispatchEvent(new Event('change', { bubbles: true })));
        expect(document.documentElement.dataset.theme).toBeUndefined();
        expect(localStorage.getItem('knight-fight-theme')).toBeNull();
    } finally {
        await act(() => root.unmount());
        localStorage.removeItem('knight-fight-theme');
        delete document.documentElement.dataset.theme;
        vi.unstubAllGlobals();
    }
});
