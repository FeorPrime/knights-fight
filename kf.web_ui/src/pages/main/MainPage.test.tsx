import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { setLanguage } from '@/shared/lib/i18n';
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppHeader } from '@/app/AppHeader';
import { AppRoutes } from '@/app/App';

vi.mock('@/widgets/api-status', () => ({ ApiStatus: () => null }));
vi.mock('@/widgets/leaderboard', () => ({ LeaderboardWidget: () => null }));
vi.mock('@/widgets/current-matches', () => ({ WatchMatchesWidget: () => null }));
vi.mock('@/widgets/lobby', () => ({ LobbyWidget: () => null }));
vi.mock('@/widgets/open-duels', () => ({ OpenDuelsWidget: () => null }));
vi.mock('@/widgets/news', () => ({ NewsWidget: () => null }));

describe('API documentation view', () => {
    afterEach(() => {
        setLanguage('en');
        localStorage.clear();
        vi.unstubAllGlobals();
        document.body.innerHTML = '';
    });

    it('opens the documentation tab with same-origin links', async () => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const container = document.createElement('div');
        document.body.appendChild(container);
        const root = createRoot(container);

        await act(async () => {
            root.render(<MemoryRouter><AppHeader /><AppRoutes /></MemoryRouter>);
        });
        const tab = Array.from(container.querySelectorAll<HTMLAnchorElement>('nav a')).find((button) =>
            button.textContent?.includes('Build a bot'),
        );
        expect(tab).toBeDefined();
        await act(async () => { tab?.click(); });

        expect(tab?.getAttribute('aria-current')).toBe('page');
        expect(Array.from(container.querySelectorAll('main a')).map((link) => link.getAttribute('href')))
            .toEqual(expect.arrayContaining([
                '/api/swagger', '/api/scalar', '/sdk/kf-sdk.zip',
                '/sdk/docs/kf-sdk-usage-guide.pptx', '/sdk/docs/kf-sdk-usage-guide.ru.pptx',
                '/sdk/docs/kf-game-rules.pptx', '/sdk/docs/kf-game-rules.ru.pptx',
                '/sdk/docs/build-from-source.md', '/sdk/docs/README.md', '/sdk/docs/getting-started.md',
            ]));
        await act(async () => { root.unmount(); });
    });

    it('switches the open guide to Russian and restores the setup step on return', async () => {
        const fetchGuide = vi.fn(async (url: string) => new Response(
            url.endsWith('.ru.md') ? '# Сборка SDK' : '# Building the SDK',
        ));
        vi.stubGlobal('fetch', fetchGuide);
        const container = document.createElement('div');
        const root = createRoot(container);
        const queryClient = new QueryClient();

        function render() {
            return (
                <QueryClientProvider client={queryClient}>
                    <MemoryRouter initialEntries={['/build-a-bot']}><AppHeader /><AppRoutes /></MemoryRouter>
                </QueryClientProvider>
            );
        }

        try {
            await act(async () => { root.render(render()); });
            const button = (label: string) => Array.from(container.querySelectorAll('button'))
                .find((candidate) => candidate.textContent === label);
            const link = (path: string) => container.querySelector<HTMLAnchorElement>('nav a[href="' + path + '"]');

            const wizard = container.querySelector('[aria-labelledby="guide-heading"]');
            expect(wizard?.querySelector('a[download][href="/sdk/kf-sdk.zip"]')).toBeTruthy();
            await act(async () => { button('Next')?.click(); });
            expect(wizard?.querySelector('pre')?.textContent).toContain('cmake -S source -B source/build');
            expect(container.querySelector('[aria-current="step"]')?.textContent).toContain('Build the SDK');
            await act(async () => { button('Open the build guide')?.click(); });
            expect(fetchGuide).toHaveBeenCalledWith('/sdk/docs/build-from-source.md', expect.any(Object));

            const language = container.querySelector<HTMLSelectElement>('select[aria-label="Language"]')!;
            await act(async () => {
                language.value = 'ru';
                language.dispatchEvent(new Event('change', { bubbles: true }));
            });
            expect(document.documentElement.lang).toBe('ru');
            expect(localStorage.getItem('knight-fight-language')).toBe('ru');
            expect(fetchGuide).toHaveBeenCalledWith('/sdk/docs/build-from-source.ru.md', expect.any(Object));
            expect(container.querySelector('a[download][href="/sdk/docs/build-from-source.ru.md"]')).toBeTruthy();

            await act(async () => { link('/news')?.click(); });
            await act(async () => { link('/build-a-bot')?.click(); });
            expect(container.querySelector('[aria-current="step"]')?.textContent).toContain('Соберите SDK');
        } finally {
            await act(async () => { root.unmount(); });
            queryClient.clear();
        }
    });
});
