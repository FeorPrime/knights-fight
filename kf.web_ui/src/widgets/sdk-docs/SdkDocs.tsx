import { useRef, useState } from 'react';
import { useTranslation } from '@/shared/lib/i18n';
import type { Language } from '@/shared/lib/i18n';
import { BotGuide } from './BotGuide';
import { useQuery } from '@tanstack/react-query';
import Markdown from 'react-markdown';
import remarkGfm from 'remark-gfm';

const sdkDocuments = [
    ['README.md', 'Documentation index', 'Оглавление'],
    ['getting-started.md', 'Getting started', 'Начало работы'],
    ['rules.md', 'Game rules', 'Правила игры'],
    ['build-from-source.md', 'Build from source', 'Сборка из исходников'],
    ['client.md', 'Client facade', 'Клиент SDK'],
    ['configuration.md', 'Configuration', 'Конфигурация'],
    ['protocol.md', 'Protocol and models', 'Протокол и модели'],
    ['http.md', 'HTTP and event streams', 'HTTP и потоки событий'],
    ['udp.md', 'UDP', 'UDP'],
    ['crypto.md', 'Cryptography', 'Криптография'],
    ['errors.md', 'Errors', 'Ошибки'],
    ['c-abi.md', 'C ABI', 'C ABI'],
    ['wrappers.md', 'Language wrappers', 'Языковые обёртки'],
    ['status.md', 'SDK status', 'Состояние SDK'],
] as const;

type DocumentFile = typeof sdkDocuments[number][0];
const linkClass = 'text-sm font-medium text-blue-700 hover:underline';

function documentUrl(file: DocumentFile, language: Language) {
    return '/sdk/docs/' + (language === 'ru' ? file.replace(/\.md$/, '.ru.md') : file);
}

function DocumentReader({ file, open }: { file: DocumentFile; open: (file: DocumentFile) => void }) {
    const { language, t } = useTranslation();
    const { data, isPending, isError, refetch } = useQuery({
        queryKey: ['sdk-document', language, file],
        queryFn: async ({ signal }) => {
            const response = await fetch(documentUrl(file, language), { signal });
            if (!response.ok || response.headers.get('content-type')?.includes('text/html')) {
                throw new Error('Could not load the SDK guide.');
            }
            return response.text();
        },
        staleTime: 5 * 60 * 1000,
        retry: false,
    });

    if (isPending) return <p role="status">{t('Loading guide…', 'Загрузка руководства…')}</p>;
    if (isError) return (
        <p role="alert">
            {t('Could not load the guide.', 'Не удалось загрузить руководство.')}{' '}
            <button type="button" className={linkClass} onClick={() => void refetch()}>{t('Try again', 'Повторить')}</button>
        </p>
    );

    return (
        <article className="min-w-0 break-words text-sm leading-relaxed text-slate-700 [&_a]:text-blue-700 [&_a]:underline [&_blockquote]:border-l-4 [&_blockquote]:border-slate-200 [&_blockquote]:pl-4 [&_code]:rounded [&_code]:bg-slate-100 [&_code]:px-1 [&_h1]:my-4 [&_h1]:text-2xl [&_h1]:font-bold [&_h2]:my-4 [&_h2]:text-xl [&_h2]:font-semibold [&_h3]:my-3 [&_h3]:text-base [&_h3]:font-semibold [&_ol]:my-3 [&_ol]:list-decimal [&_ol]:pl-6 [&_p]:my-3 [&_pre]:my-4 [&_pre]:overflow-x-auto [&_pre]:rounded-lg [&_pre]:bg-slate-100 [&_pre]:p-4 [&_pre_code]:px-0 [&_table]:w-full [&_td]:border [&_td]:border-slate-200 [&_td]:p-2 [&_th]:border [&_th]:border-slate-200 [&_th]:bg-slate-100 [&_th]:p-2 [&_ul]:my-3 [&_ul]:list-disc [&_ul]:pl-6">
            <Markdown
                remarkPlugins={[remarkGfm]}
                skipHtml
                components={{
                    a: ({ href, children }) => {
                        const [path, fragment] = (href ?? '').split('#', 2);
                        if (path && /^kf-(?:sdk-usage-guide|game-rules)(?:\.ru)?\.pptx$/.test(path)) {
                            return <a href={'/sdk/docs/' + path} download>{children}</a>;
                        }
                        const target = sdkDocuments.find(([name]) => name === path?.replace(/\.ru\.md$/, '.md'));
                        return target
                            ? <a href={documentUrl(target[0], language) + (fragment ? '#' + fragment : '')} onClick={(event) => {
                                if (fragment || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
                                event.preventDefault();
                                open(target[0]);
                            }}>{children}</a>
                            : <a href={href?.startsWith('../../') ? 'https://github.com/FeorPrime/knights-fight/blob/master/' + href.slice(6) : href}>{children}</a>;
                    },
                    table: ({ children }) => <div className="my-4 overflow-x-auto"><table>{children}</table></div>,
                }}
            >
                {data}
            </Markdown>
        </article>
    );
}

export function SdkDocs() {
    const { language, t } = useTranslation();
    const [selected, setSelected] = useState<DocumentFile>();
    const reader = useRef<HTMLDivElement>(null);

    function open(file: DocumentFile) {
        setSelected(file);
        reader.current?.focus();
    }
    return (
        <>
            <BotGuide open={open} />
            <section aria-labelledby="sdk-docs-heading" className="mt-5">
                <h2 id="sdk-docs-heading" className="font-semibold text-slate-900">{t('Markdown documentation', 'Документация Markdown')}</h2>
                <ul className="mt-2 grid gap-2 sm:grid-cols-2">
                    {sdkDocuments.map(([file, english, russian]) => (
                        <li key={file} className="flex flex-wrap items-baseline gap-x-3">
                            <button
                                type="button"
                                className={linkClass}
                                aria-pressed={selected === file}
                                onClick={() => open(file)}
                            >
                                {t(english, russian)}
                            </button>
                            <a className="text-xs text-slate-500 hover:underline" href={documentUrl(file, language)} download aria-label={t('Download ' + english + ' (Markdown)', 'Скачать: ' + russian + ' (Markdown)')}>
                                .md
                            </a>
                        </li>
                    ))}
                </ul>
                <div ref={reader} tabIndex={-1} className={selected ? 'mt-5 border-t border-slate-200 pt-4' : undefined}>
                    {selected && <DocumentReader file={selected} open={open} />}
                </div>
            </section>
        </>
    );
}
