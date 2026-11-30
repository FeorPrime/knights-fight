import raw from './announcements.md?raw';

export type Announcement = {
    date: string;
    title: string;
    body: string;
};

/**
 * Blocks are separated by blank lines; the first line of a block is
 * `date | title` and the remaining lines are the body. Malformed blocks are
 * skipped, so a typo in the file never breaks the page.
 */
export function parseAnnouncements(text: string): Announcement[] {
    return text
        .split(/\n\s*\n/)
        .map((block) => block.trim())
        .filter(Boolean)
        .map((block) => {
            const [head, ...rest] = block.split('\n');
            const [date = '', title = ''] = (head ?? '').split('|').map((part) => part.trim());
            if (!date || !title) return null;
            return { date, title, body: rest.join('\n').trim() };
        })
        .filter((item): item is Announcement => item !== null)
        .sort((a, b) => b.date.localeCompare(a.date));
}

export const announcements = parseAnnouncements(raw);
