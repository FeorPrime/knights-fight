import { ApiStatus } from '@/widgets/api-status';
import { TabBar } from '@/shared/ui/TabBar';
import { useViewStore, VIEW_LABELS, type ViewKey } from './model/viewStore';

const TABS = (Object.keys(VIEW_LABELS) as ViewKey[]).map((key) => ({
    key,
    label: VIEW_LABELS[key],
}));

export function AppHeader() {
    const { activeView, setActiveView } = useViewStore();

    return (
        <header className="sticky top-0 z-40 bg-white/80 backdrop-blur border-b border-slate-200">
            <div className="max-w-7xl mx-auto px-3 py-3 sm:px-6 flex flex-wrap items-center justify-between gap-x-6 gap-y-3">
                <div className="flex items-center gap-3">
                    {/* Brand mark */}
                    <div className="h-9 w-9 shrink-0 rounded-lg bg-gradient-to-br from-amber-500 to-rose-600 flex items-center justify-center text-white font-bold shadow-sm">
                        ⚔
                    </div>
                    <h1 className="text-lg font-bold text-slate-900 tracking-tight">
                        Knights Fights
                    </h1>
                </div>

                <div className="order-3 w-full min-w-0 overflow-x-auto xl:order-none xl:w-auto xl:flex-1">
                    <TabBar<ViewKey>
                        tabs={TABS}
                        activeKey={activeView}
                        onChange={setActiveView}
                    />
                </div>
                <ApiStatus />
            </div>
        </header>
    );
}