import { useEffect, useState } from 'react';
import {
    exportSettings,
    getPhoneSettings,
    importSettings,
    setAlertNotifications,
    setMorningSummary,
    setStatusBar,
    type PhoneSettings as Settings,
} from '../appBridge';
import { applyBrowserSettings, collectBrowserSettings, readBrowserSettings } from '../settingsBackup';

/**
 * The app's notification settings: alerts, the temperature in the status bar and the morning summary, all for
 * the default station. Only the app loads it.
 */
function PhoneSettings() {
    const [settings, setSettings] = useState<Settings>();
    const [saving, setSaving] = useState(false);
    const [backupMessage, setBackupMessage] = useState<string>();

    useEffect(() => {
        let current = true;
        getPhoneSettings()
            .then(loaded => {
                if (current) {
                    setSettings(loaded);
                }
            })
            .catch(() => {
                // Without the phone's answer the switches stay hidden rather than guessing.
            });

        return () => {
            current = false;
        };
    }, []);

    if (!settings) {
        return null;
    }

    function save(change: Promise<Settings>) {
        setSaving(true);
        change
            .then(setSettings)
            .catch(() => {
                // The switches go back to what the phone last said.
            })
            .finally(() => setSaving(false));
    }

    function handleExport() {
        setSaving(true);
        setBackupMessage(undefined);
        exportSettings(collectBrowserSettings(window.localStorage))
            .then(result => setBackupMessage(result.ok ? `Saved to Downloads as ${result.fileName}.` : result.error ?? "The settings couldn't be saved."))
            .catch(() => setBackupMessage("The settings couldn't be saved."))
            .finally(() => setSaving(false));
    }

    function handleImport() {
        setSaving(true);
        setBackupMessage(undefined);
        importSettings()
            .then(result => {
                if (!result.ok) {
                    setBackupMessage(result.error ?? undefined);
                    return;
                }

                const browser = readBrowserSettings(result.browser);
                if (!browser) {
                    setBackupMessage("That settings file couldn't be read.");
                    return;
                }

                // The page starts again so every part reads the imported choices.
                applyBrowserSettings(window.localStorage, browser);
                window.location.reload();
            })
            .catch(() => setBackupMessage("That settings file couldn't be read."))
            .finally(() => setSaving(false));
    }

    const anyOn = settings.alertsEnabled || settings.statusBarEnabled || settings.morningEnabled;

    return (
        <fieldset className="settings-phone" disabled={saving}>
            <legend>Phone</legend>
            <label className="settings-row">
                <span>Alert notifications</span>
                <input type="checkbox" checked={settings.alertsEnabled} onChange={event => save(setAlertNotifications(event.target.checked))} />
            </label>
            <label className="settings-row">
                <span>Temperature in status bar</span>
                <input type="checkbox" checked={settings.statusBarEnabled} onChange={event => save(setStatusBar(event.target.checked))} />
            </label>
            <label className="settings-row">
                <span>Morning summary</span>
                <input type="checkbox" checked={settings.morningEnabled} onChange={event => save(setMorningSummary(event.target.checked, settings.morningTime))} />
            </label>
            {settings.morningEnabled &&
                <label className="settings-row">
                    <span>Summary time</span>
                    <input
                        type="time"
                        value={settings.morningTime}
                        required
                        onChange={event => event.target.value && save(setMorningSummary(true, event.target.value))}
                    />
                </label>}
            <p className="settings-note">
                {anyOn && !settings.notificationsAllowed
                    ? "Android isn't letting the app notify. Allow notifications for Personal Weather in the phone's settings."
                    : 'All for your default station. Alerts and the status bar are checked every 15 minutes, or 30 for a Weather Underground station, and the summary comes around the time you choose.'}
            </p>
            <div className="settings-backup">
                <button type="button" onClick={handleExport}>Export settings</button>
                <button type="button" onClick={handleImport}>Import settings</button>
            </div>
            <p className="settings-note" role="status">
                {backupMessage ?? 'Your stations, names, layouts, storm towns and these settings, in a file. Keys stay on this phone.'}
            </p>
        </fieldset>
    );
}

export default PhoneSettings;
