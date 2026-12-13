import type { ComponentType } from 'react';
import RouteLink from './RouteLink';
import { CalendarIcon, HomeIcon, MapIcon, SnowflakeIcon, ThermometerIcon } from './icons';
import { appTabs, isCurrent } from '../navLinks';
import type { Route } from '../useRoute';

const icons: Partial<Record<Route, ComponentType>> = {
    '/': HomeIcon,
    '/daily': CalendarIcon,
    '/radar': MapIcon,
    '/forecast': ThermometerIcon,
    '/storm': SnowflakeIcon,
};

interface AppTabsProps {
    route: Route;
    onNavigate: (route: Route) => void;
}

/** The app's bottom bar for the pages. Settings, Help, Terms and Privacy are behind the gear instead. */
function AppTabs({ route, onNavigate }: AppTabsProps) {
    return (
        <nav className="app-tabs" aria-label="Pages">
            {appTabs.map(tab => {
                const TabIcon = icons[tab.route];
                return (
                    <RouteLink
                        key={tab.route}
                        route={tab.route}
                        onNavigate={onNavigate}
                        aria-current={isCurrent(tab.route, route) ? 'page' : undefined}
                    >
                        {TabIcon && <TabIcon />}
                        <span>{tab.label}</span>
                    </RouteLink>
                );
            })}
        </nav>
    );
}

export default AppTabs;
