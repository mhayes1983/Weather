import { lazy, Suspense } from 'react';
import RouteLink from '../components/RouteLink';
import ThemeToggle from '../components/ThemeToggle';
import UnitToggle from '../components/UnitToggle';
import { currentSetup } from '../appBridge';
import type { Unit } from '../temperature';
import type { Theme } from '../theme';
import type { Route } from '../useRoute';

// These talk to the phone, so the site's build leaves them out with this page.
const PhoneSettings = import.meta.env.MODE === 'app' ? lazy(() => import('../components/PhoneSettings')) : null;
const BackupSettings = import.meta.env.MODE === 'app' ? lazy(() => import('../components/BackupSettings')) : null;
const UpdateSettings = import.meta.env.MODE === 'app' ? lazy(() => import('../components/UpdateSettings')) : null;

interface SettingsPageProps {
    theme: Theme;
    onThemeChange: (theme: Theme) => void;
    unit: Unit;
    onUnitChange: (unit: Unit) => void;
    onNavigate: (route: Route) => void;
}

/** The app's settings, in sections, opened from the gear. The site keeps its settings popover and menu. */
function SettingsPage({ theme, onThemeChange, unit, onUnitChange, onNavigate }: SettingsPageProps) {
    const version = currentSetup()?.appVersion;
    return (
        <main className="settings-page">
            <h1>Settings</h1>

            <fieldset className="settings-phone">
                <legend>Display</legend>
                <div className="settings-row">
                    <span>Theme</span>
                    <ThemeToggle theme={theme} onChange={onThemeChange} />
                </div>
                <div className="settings-row">
                    <span>Temperature</span>
                    <UnitToggle unit={unit} onChange={onUnitChange} />
                </div>
            </fieldset>

            <Suspense fallback={null}>
                {PhoneSettings && <PhoneSettings />}
                {BackupSettings && <BackupSettings />}
            </Suspense>

            <fieldset className="settings-phone">
                <legend>Data &amp; keys</legend>
                <RouteLink className="settings-link" route="/setup" onNavigate={onNavigate}>Location, stations and keys</RouteLink>
            </fieldset>

            <Suspense fallback={null}>
                {UpdateSettings && <UpdateSettings />}
            </Suspense>

            <fieldset className="settings-phone">
                <legend>About</legend>
                <RouteLink className="settings-link" route="/help" onNavigate={onNavigate}>Help &amp; About</RouteLink>
                <RouteLink className="settings-link" route="/terms" onNavigate={onNavigate}>Terms of Use</RouteLink>
                <RouteLink className="settings-link" route="/privacy" onNavigate={onNavigate}>Privacy Policy</RouteLink>
                {version && <p className="settings-version">Version {version}</p>}
            </fieldset>
        </main>
    );
}

export default SettingsPage;
