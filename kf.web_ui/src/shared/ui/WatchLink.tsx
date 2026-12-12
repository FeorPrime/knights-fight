import type { ComponentProps, MouseEvent } from 'react';
import { Link, useInRouterContext, useLocation, useNavigate } from 'react-router-dom';
import { useTranslation } from '@/shared/lib/i18n';

type WatchLinkProps = Omit<ComponentProps<'a'>, 'href'> & { to: string };

export function WatchLink(props: WatchLinkProps) {
    const inRouter = useInRouterContext();
    if (inRouter) return <WatchRouteLink {...props} />;
    const { to, ...anchor } = props;
    return <a href={to} {...anchor} />;
}

function WatchRouteLink({ to, ...props }: WatchLinkProps) {
    const { pathname, search, hash } = useLocation();
    return <Link to={to} state={{ watchFrom: pathname + search + hash }} {...props}
        aria-current={pathname === to ? 'page' : undefined}
        onClick={event => {
            if (pathname === to && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey) event.preventDefault();
            props.onClick?.(event);
        }} />;
}

export function WatchBackLink({ className }: { className?: string }) {
    const { state } = useLocation();
    const navigate = useNavigate();
    const { t } = useTranslation();
    const origin = typeof state?.watchFrom === 'string' && /^\/(?![/\\])/.test(state.watchFrom)
        ? state.watchFrom as string : null;

    function goBack(event: MouseEvent<HTMLAnchorElement>) {
        if (!origin || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        void navigate(-1);
    }

    return <Link to={origin ?? '/'} onClick={goBack} className={className}>
        {origin ? t('← Back', '← Назад') : t('← Back to Watch', '← К списку матчей')}
    </Link>;
}
