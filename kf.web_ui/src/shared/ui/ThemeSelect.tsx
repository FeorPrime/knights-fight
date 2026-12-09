import { useTranslation } from '@/shared/lib/i18n';
import { useState } from 'react';

const STORAGE_KEY = 'knight-fight-theme';
type Theme = 'light' | 'dark' | 'system';

function readTheme(): Theme {
    const saved = document.documentElement.dataset.theme;
    return saved === 'light' || saved === 'dark' ? saved : 'system';
}

export function ThemeSelect() {
    const { t } = useTranslation();
    const [theme, setTheme] = useState(readTheme);

    function changeTheme(next: Theme) {
        setTheme(next);
        const root = document.documentElement;
        if (next === 'system') delete root.dataset.theme;
        else root.dataset.theme = next;

        try {
            if (next === 'system') localStorage.removeItem(STORAGE_KEY);
            else localStorage.setItem(STORAGE_KEY, next);
        } catch {
            return;
        }
    }

    return (
        <select
            aria-label={t('Theme', 'Тема')}
            value={theme}
            onChange={(event) => changeTheme(event.currentTarget.value as Theme)}
            className="rounded-md border border-slate-300 bg-white px-2 py-1 text-sm text-slate-700"
        >
            <option value="system">{t('System', 'Системная')}</option>
            <option value="light">{t('Light', 'Светлая')}</option>
            <option value="dark">{t('Dark', 'Тёмная')}</option>
        </select>
    );
}
