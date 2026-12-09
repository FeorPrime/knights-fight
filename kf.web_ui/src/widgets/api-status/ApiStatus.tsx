import { useTranslation } from '@/shared/lib/i18n';
import { useQuery } from '@tanstack/react-query';
import { cn } from '@/shared/lib/cn';

export function ApiStatus() {
    const { t } = useTranslation();
    const { status } = useQuery({
        queryKey: ['api-health'],
        queryFn: async ({ signal }) => {
            const response = await fetch('/api/health', {
                cache: 'no-store',
                signal: AbortSignal.any([signal, AbortSignal.timeout(4_000)]),
            });
            if (!response.ok || await response.text() !== 'online') {
                throw new Error('API health check failed');
            }
            return true;
        },
        refetchInterval: 15_000,
        retry: false,
    });

    const label = status === 'success' ? t('API online', 'API доступен')
        : status === 'error' ? t('API under maintenance', 'API на обслуживании') : t('Checking API…', 'Проверка API…');

    return (
        <span
            role="status"
            className={cn(
                'inline-flex shrink-0 items-center gap-2 rounded-full px-3 py-1 text-xs font-medium',
                status === 'success' && 'bg-emerald-50 text-emerald-800',
                status === 'error' && 'bg-amber-50 text-amber-900',
                status === 'pending' && 'bg-slate-100 text-slate-600',
            )}
        >
            <span aria-hidden="true" className="size-2 rounded-full bg-current" />
            {label}
        </span>
    );
}
