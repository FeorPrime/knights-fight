import { describe, expect, it } from 'vitest';
import { parseAnnouncements } from './announcements';

describe('parseAnnouncements', () => {
    it('parses blocks of "date | title" followed by a body', () => {
        const text = [
            '2026-11-30 | The arena is open',
            'Knights Fight has launched — register a challenger!',
            '',
            '2026-11-28 | Every fight is recorded',
            'Finished matches are stored turn by turn.',
            'Open any match to replay the board.',
        ].join('\n');

        const items = parseAnnouncements(text);

        expect(items).toHaveLength(2);
        expect(items[0]).toEqual({
            date: '2026-11-30',
            title: 'The arena is open',
            body: 'Knights Fight has launched — register a challenger!',
        });
        expect(items[1].body).toBe(
            'Finished matches are stored turn by turn.\nOpen any match to replay the board.',
        );
    });

    it('sorts the newest date first', () => {
        const text = [
            '2026-11-25 | Old',
            'body',
            '',
            '2026-11-30 | New',
            'body',
        ].join('\n');

        expect(parseAnnouncements(text).map((item) => item.title)).toEqual(['New', 'Old']);
    });

    it('skips malformed blocks instead of breaking the page', () => {
        const text = [
            'no pipe and no title',
            '',
            '2026-11-30 | Valid',
            'body',
        ].join('\n');

        const items = parseAnnouncements(text);
        expect(items).toHaveLength(1);
        expect(items[0].title).toBe('Valid');
    });
});
