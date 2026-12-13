import type { Route } from './useRoute';

export const navLinks: { route: Route; label: string }[] = [
    { route: '/', label: 'Station' },
    { route: '/daily', label: 'Daily Forecast' },
    { route: '/radar', label: 'Maps' },
    { route: '/forecast', label: 'Temperature Forecast' },
    { route: '/storm', label: 'Storm Forecast' },
    { route: '/help', label: 'Help' },
];

/** The app's bottom tabs: the pages, with short labels and icons. Help is under Settings. */
export const appTabs: { route: Route; label: string }[] = [
    { route: '/', label: 'Station' },
    { route: '/daily', label: 'Daily' },
    { route: '/radar', label: 'Maps' },
    { route: '/forecast', label: 'Temps' },
    { route: '/storm', label: 'Storm' },
];

export const legalLinks: { route: Route; label: string }[] = [
    { route: '/terms', label: 'Terms of Use' },
    { route: '/privacy', label: 'Privacy Policy' },
];

export function isCurrent(link: Route, route: Route) {
    return route === link || route.startsWith(`${link}/`) || (link === '/' && route === '/alerts');
}
