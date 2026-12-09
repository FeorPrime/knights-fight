import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppHeader } from '@/app/AppHeader';
import { useViewStore } from '@/app/model/viewStore';
import { MainPage } from './MainPage';

vi.mock('@/widgets/api-status', () => ({ ApiStatus: () => null }));
vi.mock('@/widgets/leaderboard', () => ({ LeaderboardWidget: () => null }));
vi.mock('@/widgets/current-matches', () => ({ CurrentMatchesWidget: () => null }));
vi.mock('@/widgets/lobby', () => ({ LobbyWidget: () => null }));
vi.mock('@/widgets/open-duels', () => ({ OpenDuelsWidget: () => null }));
vi.mock('@/widgets/news', () => ({ NewsWidget: () => null }));

describe('API documentation view', () => {
    afterEach(() => {
        useViewStore.getState().setActiveView('leaderboard');
        document.body.innerHTML = '';
    });

    it('opens the documentation tab with same-origin links', async () => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const container = document.createElement('div');
        document.body.appendChild(container);
        const root = createRoot(container);

        await act(async () => {
            root.render(<MemoryRouter><AppHeader /><MainPage /></MemoryRouter>);
        });
        const tab = Array.from(container.querySelectorAll('button')).find((button) =>
            button.textContent?.includes('API Documentation'),
        );
        expect(tab).toBeDefined();
        await act(async () => { tab?.click(); });

        expect(useViewStore.getState().activeView).toBe('docs');
        expect(Array.from(container.querySelectorAll('main a')).map((link) => link.getAttribute('href')))
            .toEqual(expect.arrayContaining([
                '/api/swagger', '/api/scalar', '/sdk/kf-sdk.zip',
                '/sdk/docs/kf-sdk-usage-guide.pptx', '/sdk/docs/kf-sdk-usage-guide.ru.pptx',
                '/sdk/docs/build-from-source.md', '/sdk/docs/README.md', '/sdk/docs/getting-started.md',
            ]));
        await act(async () => { root.unmount(); });
    });
});
