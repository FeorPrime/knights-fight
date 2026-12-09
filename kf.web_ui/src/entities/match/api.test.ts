import { afterEach, describe, expect, it, vi } from 'vitest';
import { matchApi } from './api';

/**
 * ky 2.x builds a `Request` for every call, and jsdom has no base URL for a
 * relative one - `new Request('/api/...')` throws outside a browser. The stub
 * below gives the request an absolute URL, so the real ky and the real
 * `apiClient` can be exercised here.
 *
 * The module under test is NOT mocked: a test that mocks the API it is
 * supposed to pin only checks the mock's own literals.
 */
class FakeRequest {
    url: string;
    headers: Headers;

    constructor(input: unknown, init?: RequestInit) {
        this.url = new URL(String(input), 'http://localhost/').toString();
        this.headers = new Headers(init?.headers);
    }

    clone() {
        return new FakeRequest(this.url);
    }
}

function stubFetch(body: unknown) {
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) =>
        new Response(JSON.stringify(body), {
            status: 200,
            headers: { 'Content-Type': 'application/json' },
        }));

    vi.stubGlobal('Request', FakeRequest);
    vi.stubGlobal('fetch', fetchMock);

    return fetchMock;
}

/**
 * The URL the client really asked for. The request is the first argument the
 * stubbed fetch received.
 */
function requestedUrl(fetchMock: ReturnType<typeof stubFetch>): string {
    const request = fetchMock.mock.calls[0][0] as unknown as { url: string };
    return request.url;
}

describe('matchApi', () => {
    afterEach(() => {
        vi.unstubAllGlobals();
    });

    it('reads the state of a match from the documented URL', async () => {
        const fetchMock = stubFetch({ matchId: 'abc-123' });

        const state = await matchApi.getState('abc-123');

        expect(state.matchId).toBe('abc-123');
        expect(fetchMock).toHaveBeenCalledTimes(1);
        expect(requestedUrl(fetchMock)).toBe('http://localhost/api/match/abc-123/state?roster=1');
    });

    it('builds the URL of the event stream', () => {
        expect(matchApi.streamUrl('abc-123')).toBe('/api/match/abc-123/stream?roster=1');
    });

    it('reads match history from the history endpoint', async () => {
        const frames = [{ matchId: 'abc-123', kind: 'turn', turnNumber: 1, events: [] }];
        const fetchMock = stubFetch(frames);

        expect(await matchApi.getHistory('abc-123')).toEqual(frames);
        expect(requestedUrl(fetchMock)).toBe('http://localhost/api/match/abc-123/history?roster=1');
    });
});
