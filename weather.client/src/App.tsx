import { lazy, Suspense, useEffect, useState } from 'react';
import { fetchStations, type StationSummary } from './api/station';
import { currentSetup, setPhoneDisplay } from './appBridge';
import ErrorBoundary from './components/ErrorBoundary';
import NavBar from './components/NavBar';
import SettingsPanel from './components/SettingsPanel';
import SiteFooter from './components/SiteFooter';
import { homeStation, loadDefaultStation, saveDefaultStation } from './defaultStation';
import AlertsPage from './pages/AlertsPage';
import DailyForecastPage from './pages/DailyForecastPage';
import ForecastDayPage from './pages/ForecastDayPage';
import ForecastPage from './pages/ForecastPage';
import SnowPage from './pages/SnowPage';
import HelpPage from './pages/HelpPage';
import PrivacyPage from './pages/PrivacyPage';
import StationPage from './pages/StationPage';
import TermsPage from './pages/TermsPage';
import { addSavedStation, loadSavedStations, removeSavedStation, watchSavedStations } from './savedStations';
import { loadStationNames, renameStation, stationName, watchStationNames } from './stationNames';
import { loadUnit, saveUnit, type Unit } from './temperature';
import { applyTheme, loadTheme, saveTheme, type Theme } from './theme';
import { forecastDate, useRoute, type Route } from './useRoute';
import { usePullRefresh, type PullState } from './usePullRefresh';
import PullIndicator from './components/PullIndicator';
import AppTabs from './components/AppTabs';
import './App.css';

// Leaflet is large, so it only loads when the radar page opens.
const RadarPage = lazy(() => import('./pages/RadarPage'));

// Setup is only in the Android app, so the site's build leaves this out.
const SetupPage = import.meta.env.MODE === 'app' ? lazy(() => import('./pages/SetupPage')) : null;
const SettingsPage = import.meta.env.MODE === 'app' ? lazy(() => import('./pages/SettingsPage')) : null;

const titles: Partial<Record<Route, string>> = {
    '/': 'Weather Station',
    '/alerts': 'Weather Alerts',
    '/forecast': 'Temperature Forecast',
    '/storm': 'Storm Forecast',
    '/storm/hourly': 'Hourly Storm Forecast',
    '/radar': 'Weather Maps',
    '/help': 'Help & About',
    '/terms': 'Terms of Use',
    '/privacy': 'Privacy Policy',
    '/setup': 'Setup',
    '/settings': 'Settings',
};

const noPull: PullState = { distance: 0, refreshing: false };

// The site has no pull to refresh, and the build drops the hook from it.
const usePull: (enabled: boolean, onRefresh: () => void) => PullState =
    import.meta.env.MODE === 'app' ? usePullRefresh : () => noPull;

function App() {
    const [route, navigate] = useRoute();
    const [unit, setUnit] = useState(loadUnit);
    const [theme, setTheme] = useState(loadTheme);
    const [defaultStation, setDefaultStation] = useState(loadDefaultStation);
    const [station, setStation] = useState(defaultStation);
    const [savedStations, setSavedStations] = useState(loadSavedStations);
    const [stationNames, setStationNames] = useState(loadStationNames);
    const [forecastOpened, setForecastOpened] = useState(route === '/forecast');
    const onSnow = route === '/storm' || route === '/storm/hourly';
    const [snowOpened, setSnowOpened] = useState(onSnow);

    // The forecast page mounts on first visit, then stays mounted to keep its table and columns.
    if (route === '/forecast' && !forecastOpened) {
        setForecastOpened(true);
    }

    if (onSnow && !snowOpened) {
        setSnowOpened(true);
    }

    const date = forecastDate(route);

    // Pull to refresh is the app's, for the pages that load on their own. Remounting the Temperature or Storm
    // Forecast table would drop what Go loaded, and the map uses drags itself.
    const [refreshKey, setRefreshKey] = useState(0);
    const pullPage = route === '/' || route === '/daily' || route === '/alerts' || date !== undefined;
    const pull = usePull(pullPage && currentSetup()?.complete === true, () => setRefreshKey(key => key + 1));

    // A saved default can outlive its station if the configured list changes.
    useEffect(() => {
        const saved = loadDefaultStation();
        if (saved === homeStation || loadSavedStations().some(other => other.id === saved)) {
            return;
        }

        const controller = new AbortController();
        fetchStations(controller.signal)
            .then(stations => {
                // A newer choice made while this was loading stays.
                if (!stations.some(other => other.id === saved) && loadDefaultStation() === saved) {
                    saveDefaultStation(homeStation);
                    setDefaultStation(homeStation);
                    setStation(current => current === saved ? homeStation : current);
                }
            })
            .catch(() => {
                // The list can't be checked, so the saved default stays.
            });

        return () => controller.abort();
    }, []);

    useEffect(() => watchSavedStations(setSavedStations), []);

    // The phone's widget and alerts follow the default station, its given name and the unit.
    useEffect(() => {
        if (import.meta.env.MODE === 'app') {
            setPhoneDisplay(defaultStation, stationName(stationNames, defaultStation, undefined) ?? null, unit).catch(() => {
                // The widget keeps its last station until the next change reaches it.
            });
        }
    }, [defaultStation, stationNames, unit]);

    useEffect(() => watchStationNames(setStationNames), []);

    useEffect(() => {
        document.title = titles[route] ?? 'Daily Forecast';
    }, [route]);

    function handleUnitChange(next: Unit) {
        setUnit(next);
        saveUnit(next);
    }

    function handleThemeChange(next: Theme) {
        setTheme(next);
        applyTheme(next);
        saveTheme(next);
    }

    function handleDefaultChange(id: string) {
        setDefaultStation(id);
        saveDefaultStation(id);
    }

    function handleStationSaved(saved: StationSummary) {
        setSavedStations(addSavedStation(savedStations, saved));
    }

    function handleStationRenamed(id: string, name: string | null) {
        setStationNames(renameStation(stationNames, id, name));
    }

    function handleStationRemoved(id: string) {
        setSavedStations(removeSavedStation(savedStations, id));

        const nextDefault = defaultStation === id ? homeStation : defaultStation;
        if (nextDefault !== defaultStation) {
            handleDefaultChange(nextDefault);
        }

        if (station === id) {
            setStation(nextDefault);
        }
    }

    const stationControls = {
        selected: station,
        onStationChange: setStation,
        defaultStation,
        onDefaultChange: handleDefaultChange,
        savedStations,
        onStationSaved: handleStationSaved,
        onStationRemoved: handleStationRemoved,
        stationNames,
        onStationRenamed: handleStationRenamed,
    };

    if (SetupPage && (route === '/setup' || !currentSetup()?.complete)) {
        return <main><Suspense fallback={<p>Loading setup…</p>}><SetupPage /></Suspense></main>;
    }

    return (
        <>
            <NavBar
                route={route}
                onNavigate={navigate}
                settings={<SettingsPanel theme={theme} onThemeChange={handleThemeChange} unit={unit} onUnitChange={handleUnitChange} />}
            />
            {import.meta.env.MODE === 'app' && <PullIndicator {...pull} />}
            {route === '/' && <StationPage key={refreshKey} selected={station} stationControls={stationControls} unit={unit} onNavigate={navigate} />}
            {route === '/radar' &&
                <ErrorBoundary message="The radar page couldn't be loaded.">
                    <Suspense fallback={<main><p>Loading radar…</p></main>}><RadarPage unit={unit} /></Suspense>
                </ErrorBoundary>}
            {route === '/alerts' && <AlertsPage key={refreshKey} station={station} stationNames={stationNames} onNavigate={navigate} />}
            {route === '/daily' && <DailyForecastPage key={refreshKey} station={station} stationControls={stationControls} unit={unit} onNavigate={navigate} />}
            {date && <ForecastDayPage key={refreshKey} date={date} station={station} stationNames={stationNames} unit={unit} onNavigate={navigate} />}
            {forecastOpened && <ForecastPage hidden={route !== '/forecast'} unit={unit} station={station} savedStations={savedStations} stationNames={stationNames} />}
            {snowOpened && <SnowPage route={route} onNavigate={navigate} />}
            {route === '/help' && <HelpPage onNavigate={navigate} />}
            {route === '/terms' && <TermsPage onNavigate={navigate} />}
            {route === '/privacy' && <PrivacyPage onNavigate={navigate} />}
            {SettingsPage && route === '/settings' &&
                <Suspense fallback={null}>
                    <SettingsPage theme={theme} onThemeChange={handleThemeChange} unit={unit} onUnitChange={handleUnitChange} onNavigate={navigate} />
                </Suspense>}
            {/* The app's Terms and Privacy are under Settings, and its pages are in the tabs. */}
            {import.meta.env.MODE === 'app'
                ? <AppTabs route={route} onNavigate={navigate} />
                : <SiteFooter onNavigate={navigate} />}
        </>
    );
}

export default App;
