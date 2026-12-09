import { useState } from 'react';
import { useTranslation } from '@/shared/lib/i18n';

const platforms = ['Windows', 'macOS', 'Linux'] as const;
const runtimes = ['C#', 'C++', 'Python', 'Rust', 'Go'] as const;
const storageKey = 'knight-fight-bot-guide';
type Platform = typeof platforms[number];
type Runtime = typeof runtimes[number];
type Progress = { platform: Platform; runtime: Runtime; step: number };
type GuideDoc = 'build-from-source.md' | 'getting-started.md' | 'wrappers.md' | 'client.md' | 'protocol.md';

const defaults: Progress = { platform: 'Windows', runtime: 'C#', step: 0 };
const controlClass = 'rounded-md border border-slate-300 px-3 py-1.5 text-sm disabled:opacity-50';
const linkClass = 'font-medium text-blue-700 hover:underline';

function readProgress(): Progress {
    try {
        const saved: Partial<Progress> = JSON.parse(localStorage.getItem(storageKey) ?? '{}');
        return {
            platform: saved.platform && platforms.includes(saved.platform) ? saved.platform : defaults.platform,
            runtime: saved.runtime && runtimes.includes(saved.runtime) ? saved.runtime : defaults.runtime,
            step: typeof saved.step === 'number' && Number.isInteger(saved.step) && saved.step >= 0 && saved.step < 4
                ? saved.step : defaults.step,
        };
    } catch {
        return defaults;
    }
}

const build = {
    Windows: [
        '& "$env:VCPKG_ROOT/vcpkg.exe" install curl:x64-windows openssl:x64-windows --classic',
        'cmake -S kf.sdk -B kf.sdk/build -A x64 "-DCMAKE_TOOLCHAIN_FILE=$env:VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake" -DVCPKG_TARGET_TRIPLET=x64-windows',
        'cmake --build kf.sdk/build --config Release --parallel',
        '$env:PATH = "$env:VCPKG_ROOT/installed/x64-windows/bin;$env:PATH"',
        '$env:KF_SDK_LIBRARY = "$PWD/kf.sdk/build/Release/kf_sdk_c.dll"',
    ],
    macOS: [
        'cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release -DOPENSSL_ROOT_DIR="$(brew --prefix openssl@3)"',
        'cmake --build kf.sdk/build --parallel',
    ],
    Linux: [
        'cmake -S kf.sdk -B kf.sdk/build -DCMAKE_BUILD_TYPE=Release',
        'cmake --build kf.sdk/build --parallel',
    ],
};

const runtimeTools = {
    'C#': '.NET 10 SDK',
    'C++': 'C++23',
    Python: 'Python 3 + pip',
    Rust: 'Rust + Cargo',
    Go: 'Go + cgo',
};

const verify = {
    'C++': '',
    Python: 'python -m pip install -e kf.sdk/wrappers/python\npython -c "from kf_sdk import abi_version; print(abi_version())"',
    Rust: 'cargo test --manifest-path kf.sdk/wrappers/rust/Cargo.toml',
    Go: 'cd kf.sdk/wrappers/go\ngo test ./...',
};

function CommandBlock({ command }: { command: string }) {
    const { t } = useTranslation();
    const [status, setStatus] = useState<'idle' | 'copied' | 'failed'>('idle');

    async function copy() {
        try {
            await navigator.clipboard.writeText(command);
            setStatus('copied');
        } catch {
            setStatus('failed');
        }
    }

    return (
        <div className="space-y-2">
            <pre className="overflow-x-auto rounded-lg bg-slate-100 p-3"><code>{command}</code></pre>
            <button type="button" className={controlClass} onClick={() => void copy()}>
                {t('Copy commands', 'Копировать команды')}
            </button>
            <span role="status" className="ml-2">
                {status === 'copied' && t('Copied', 'Скопировано')}
                {status === 'failed' && t('Select the commands to copy them manually.', 'Выделите команды и скопируйте их вручную.')}
            </span>
        </div>
    );
}

export function BotGuide({ open }: { open: (file: GuideDoc) => void }) {
    const { t } = useTranslation();
    const [progress, setProgress] = useState(readProgress);
    const { platform, runtime, step } = progress;

    function update(changes: Partial<Progress>) {
        const next = { ...progress, ...changes };
        setProgress(next);
        try {
            localStorage.setItem(storageKey, JSON.stringify(next));
        } catch {
            // The current session retains progress.
        }
    }

    const steps = [
        t('Choose your tools', 'Выберите инструменты'),
        t('Build the SDK', 'Соберите SDK'),
        t('Run your first bot', 'Запустите первого бота'),
        t('Write a strategy', 'Напишите стратегию'),
    ];

    return (
        <section className="space-y-4 rounded-xl border border-slate-200 bg-slate-50 p-4 sm:p-5" aria-labelledby="guide-heading">
            <h2 id="guide-heading" className="text-lg font-semibold">{t('Bot setup guide', 'Мастер настройки бота')}</h2>
            <ol className="flex flex-wrap gap-2 text-sm">
                {steps.map((label, index) => (
                    <li key={index}>
                        <button type="button" className={`${controlClass} aria-[current=step]:bg-indigo-100 aria-[current=step]:text-indigo-800`}
                            aria-current={step === index ? 'step' : undefined} onClick={() => update({ step: index })}>
                            {index + 1}. {label}
                        </button>
                    </li>
                ))}
            </ol>
            <div className="space-y-3 text-sm leading-relaxed text-slate-700">
                {step === 0 && <>
                    <div className="flex flex-wrap gap-4">
                        <label className="flex items-center gap-2">
                            {t('Operating system', 'Операционная система')}
                            <select value={platform} className={controlClass} onChange={(event) => update({ platform: event.currentTarget.value as Platform })}>
                                {platforms.map((value) => <option key={value}>{value}</option>)}
                            </select>
                        </label>
                        <label className="flex items-center gap-2">
                            {t('Programming language', 'Язык программирования')}
                            <select value={runtime} className={controlClass} onChange={(event) => update({ runtime: event.currentTarget.value as Runtime })}>
                                {runtimes.map((value) => <option key={value}>{value}</option>)}
                            </select>
                        </label>
                    </div>
                    <p>{t('You need CMake 3.28+, a C++23 toolchain, and the OpenSSL and libcurl development packages to build the native SDK.',
                        'Для сборки SDK понадобятся CMake 3.28+, инструменты для C++23 и пакеты разработки OpenSSL и libcurl.')}</p>
                    <p>{t('Tools for your bot', 'Инструменты для бота')} · <code>{runtimeTools[runtime]}</code></p>
                    <CommandBlock command={'git clone https://github.com/FeorPrime/knights-fight.git\ncd knights-fight'} />
                </>}
                {step === 1 && <>
                    <p>{t('Install the platform dependencies from the build guide, then run these commands from the repository root. On Windows use PowerShell with VCPKG_ROOT configured.',
                        'Установите зависимости для своей системы по инструкции по сборке и выполните команды из корня репозитория. В Windows используйте PowerShell с настроенной переменной VCPKG_ROOT.')}</p>
                    <button type="button" className={linkClass} onClick={() => open('build-from-source.md')}>{t('Open the build guide', 'Открыть инструкцию по сборке')}</button>
                    <CommandBlock key={platform} command={build[platform].join('\n')} />
                    <p>{t('After the build, the SDK directory contains the C++ library and the shared C ABI library used by the wrappers.',
                        'После сборки в каталоге сборки SDK появятся библиотека C++ и динамическая библиотека C ABI для языковых обёрток.')}</p>
                </>}
                {step === 2 && (runtime === 'C#' ? <>
                    <p>{t('With .NET 10 and a running local development API, register a unique challenger name once. Start a second challenger to get matched. Run only the second command when restarting a registered bot.',
                        'Установите .NET 10 и запустите локальный API. Один раз зарегистрируйте бойца с уникальным именем. Для подбора матча запустите второго бойца. При повторном запуске зарегистрированного бота используйте только вторую команду.')}</p>
                    <CommandBlock command={'dotnet run --project kf.bot -- create bots/mybot.json MyBot --api http://localhost:5000/api --udp-port 5051\ndotnet run --project kf.bot -- run bots/mybot.json'} />
                    <p>{t('The bot queues in the lobby and starts playing when it is matched. Keep its credentials in the local bots directory.',
                        'Бот встаёт в очередь в лобби и вступает в бой после подбора соперника. Храните данные для входа в локальном каталоге bots.')}</p>
                </> : <>
                    {runtime === 'Go' && platform === 'Windows' && <p>
                        {t('The Go wrapper needs a cgo-compatible C compiler and a linkable SDK library. The Windows Go build has not been verified. On Linux and macOS, run the check below after building the SDK.',
                            'Для обёртки Go нужны компилятор C с поддержкой cgo и библиотека SDK для компоновки. Сборка Go для Windows пока не проверена. В Linux и macOS выполните команды ниже после сборки SDK.')}
                    </p>}
                    {verify[runtime] && !(runtime === 'Go' && platform === 'Windows') && (
                        <CommandBlock key={runtime} command={verify[runtime]} />
                    )}
                    <p>{t('Use the SDK example to open a client. Register a challenger once before running the login and lobby example. With a local development API, use HTTP port 5000 and UDP port 5051. A second ready challenger is needed before the lobby returns a match ID.',
                        'Откройте клиент по примеру из SDK. Перед запуском примера входа и подключения к лобби один раз зарегистрируйте бойца. Для локального API используйте порт HTTP 5000 и порт UDP 5051. Лобби вернёт идентификатор матча, когда будет готов второй боец.')}</p>
                    <button type="button" className={linkClass} onClick={() => open(runtime === 'C++' ? 'client.md' : 'wrappers.md')}>
                        {t('Open the SDK example', 'Открыть пример SDK')}
                    </button>
                </>)}
                {step === 3 && <>
                    <p>{t('Read the match state and identify your fighter. Start by choosing an attack when the opponent is within range, or a move or turn to get into position. Submit the command, wait for a new turn, and repeat until the match ends.',
                        'Прочитайте состояние матча и определите своего бойца. Для начала атакуйте, когда соперник в зоне поражения, или двигайтесь и поворачивайтесь, чтобы занять позицию. Отправьте команду, дождитесь нового хода и повторяйте до конца матча.')}</p>
                    <button type="button" className={linkClass} onClick={() => open('protocol.md')}>{t('Read the command and match models', 'Изучить команды и модели матча')}</button>
                </>}
            </div>
            <div className="flex gap-2">
                <button type="button" className={controlClass} disabled={step === 0} onClick={() => update({ step: step - 1 })}>{t('Back', 'Назад')}</button>
                {step < steps.length - 1 && <button type="button" className={controlClass} onClick={() => update({ step: step + 1 })}>{t('Next', 'Далее')}</button>}
            </div>
        </section>
    );
}
