import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import Markdown from 'react-markdown';
import remarkGfm from 'remark-gfm';

const sdkDocuments = [
    ['README.md', 'Documentation index'],
    ['getting-started.md', 'Getting started'],
    ['build-from-source.md', 'Build from source'],
    ['client.md', 'Client facade'],
    ['configuration.md', 'Configuration'],
    ['protocol.md', 'Protocol and models'],
    ['http.md', 'HTTP and event streams'],
    ['udp.md', 'UDP'],
    ['crypto.md', 'Cryptography'],
    ['errors.md', 'Errors'],
    ['c-abi.md', 'C ABI'],
    ['wrappers.md', 'Language wrappers'],
    ['status.md', 'SDK status'],
] as const;

type DocumentFile = typeof sdkDocuments[number][0];
const linkClass = 'text-sm font-medium text-blue-700 hover:underline';

function DocumentReader({ file, open }: { file: DocumentFile; open: (file: DocumentFile) => void }) {
    const { data, isPending, isError, refetch } = useQuery({
        queryKey: ['sdk-document', file],
        queryFn: async ({ signal }) => {
            const response = await fetch(`/sdk/docs/${file}`, { signal });
            if (!response.ok || response.headers.get('content-type')?.includes('text/html')) {
                throw new Error('Could not load the SDK guide.');
            }
            return response.text();
        },
        staleTime: 5 * 60 * 1000,
        retry: false,
    });

    if (isPending) return <p role="status">Loading guide…</p>;
    if (isError) return (
        <p role="alert">
            Could not load the guide.{' '}
            <button type="button" className={linkClass} onClick={() => void refetch()}>Try again</button>
        </p>
    );

    return (
        <article className="min-w-0 break-words text-sm leading-relaxed text-slate-700 [&_a]:text-blue-700 [&_a]:underline [&_blockquote]:border-l-4 [&_blockquote]:border-slate-200 [&_blockquote]:pl-4 [&_code]:rounded [&_code]:bg-slate-100 [&_code]:px-1 [&_h1]:my-4 [&_h1]:text-2xl [&_h1]:font-bold [&_h2]:my-4 [&_h2]:text-xl [&_h2]:font-semibold [&_h3]:my-3 [&_h3]:text-base [&_h3]:font-semibold [&_ol]:my-3 [&_ol]:list-decimal [&_ol]:pl-6 [&_p]:my-3 [&_pre]:my-4 [&_pre]:overflow-x-auto [&_pre]:rounded-lg [&_pre]:bg-slate-100 [&_pre]:p-4 [&_pre_code]:px-0 [&_table]:w-full [&_td]:border [&_td]:border-slate-200 [&_td]:p-2 [&_th]:border [&_th]:border-slate-200 [&_th]:bg-slate-100 [&_th]:p-2 [&_ul]:my-3 [&_ul]:list-disc [&_ul]:pl-6">
            <Markdown
                remarkPlugins={[remarkGfm]}
                skipHtml
                components={{
                    a: ({ href, children }) => {
                        const target = sdkDocuments.find(([name]) => name === href);
                        return target
                            ? <a href={`/sdk/docs/${target[0]}`} onClick={(event) => {
                                if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
                                event.preventDefault();
                                open(target[0]);
                            }}>{children}</a>
                            : <a href={href}>{children}</a>;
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
    const [selected, setSelected] = useState<DocumentFile>();
    return (
        <section aria-labelledby="sdk-docs-heading" className="mt-5">
            <h4 id="sdk-docs-heading" className="font-semibold text-slate-900">Markdown documentation</h4>
            <ul className="mt-2 grid gap-2 sm:grid-cols-2">
                {sdkDocuments.map(([file, title]) => (
                    <li key={file} className="flex flex-wrap items-baseline gap-x-3">
                        <button
                            type="button"
                            className={linkClass}
                            aria-pressed={selected === file}
                            onClick={() => setSelected(file)}
                        >
                            {title}
                        </button>
                        <a className="text-xs text-slate-500 hover:underline" href={`/sdk/docs/${file}`} download aria-label={`Download ${title} Markdown`}>
                            .md
                        </a>
                    </li>
                ))}
            </ul>
            {selected && (
                <div className="mt-5 border-t border-slate-200 pt-4">
                    <DocumentReader file={selected} open={setSelected} />
                </div>
            )}
        </section>
    );
}
