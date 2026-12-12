import { useTranslation } from '@/shared/lib/i18n';

export function QueueFilter({ value, onChange, className }: {
    value: string;
    onChange: (value: string) => void;
    className?: string;
}) {
    const { t } = useTranslation();
    return <label className="grid gap-1 font-medium">
        {t('Queue', 'Очередь')}
        <select className={className} value={value} onChange={event => onChange(event.currentTarget.value)}>
            <option value="">{t('All queues', 'Все очереди')}</option>
            <option value="ranked">{t('Ranked', 'Рейтинговые')}</option>
            <option value="duels">{t('Duels', 'Дуэли')}</option>
            <option value="4ffa">4FFA</option>
        </select>
    </label>;
}
