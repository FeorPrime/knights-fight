import { afterEach, describe, expect, it, vi } from 'vitest';
import { equipmentStatsApi } from './api';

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
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) => new Response(JSON.stringify(body), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
    }));
    vi.stubGlobal('Request', FakeRequest);
    vi.stubGlobal('fetch', fetchMock);
    return fetchMock;
}

describe('equipmentStatsApi', () => {
    afterEach(() => {
        vi.unstubAllGlobals();
    });

    it('reads the documented equipment statistics route and response shape', async () => {
        const response = {
            weapons: [{ itemName: 'Sword', appearances: 3, wins: 1, draws: 1, winRatePercent: 33.33 }],
            offhandItems: [],
            bonuses: [],
        };
        const fetchMock = stubFetch(response);

        expect(await equipmentStatsApi.getEquipmentStats()).toEqual(response);
        expect(fetchMock).toHaveBeenCalledTimes(1);
        const request = fetchMock.mock.calls[0][0] as unknown as { url: string };
        expect(request.url).toBe('http://localhost/api/stats/equipment');
    });
});