import { useEffect } from 'react';
import { create } from 'zustand';

export type Language = 'en' | 'ru';
const storageKey = 'knight-fight-language';

function readLanguage(): Language {
    try {
        return localStorage.getItem(storageKey) === 'ru' ? 'ru' : 'en';
    } catch {
        return 'en';
    }
}

export const useLanguage = create<Language>(() => readLanguage());

export function setLanguage(language: Language) {
    useLanguage.setState(language, true);
    try {
        localStorage.setItem(storageKey, language);
    } catch {
        // The selection still works for the current visit.
    }
}

export function useTranslation() {
    const language = useLanguage();
    return { language, t: (english: string, russian: string) => language === 'ru' ? russian : english };
}

export function useDocumentLanguage() {
    const language = useLanguage();
    useEffect(() => {
        document.documentElement.lang = language;
    }, [language]);
}

export const viewLabels = {
    watch: ['Watch', 'Матчи'],
    leaderboard: ['Leaderboard', 'Рейтинг'],
    lobby: ['Lobby & Duels', 'Лобби и дуэли'],
    stats: ['Equipment stats', 'Статистика снаряжения'],
    docs: ['Build a bot', 'Создать бота'],
    news: ['News', 'Новости'],
} as const;
