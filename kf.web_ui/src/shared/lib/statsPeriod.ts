export type Period = 'all' | '7d' | '30d' | '90d';

export function parsePeriod(value: string | null): Period {
    return value === '7d' || value === '30d' || value === '90d' ? value : 'all';
}
