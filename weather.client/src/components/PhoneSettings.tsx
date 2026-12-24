import { useEffect, useState } from 'react';
import {
    getPhoneSettings,
    setAlertNotifications,
    setMorningSummary,
    setStatusBar,
    setWatch,
    type PhoneSettings as Settings,
} from '../appBridge';

/**
 * The app's notification and watch settings: alerts, the temperature in the status bar, the morning summary and the
 * weather sent to a watch, all for
 * the default station. Only the app loads it.
 */
function PhoneSettings() {
    const [settings, setSettings] = useState<Settings>();
    const [saving, setSaving] = useState(false);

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

    const anyOn = settings.alertsEnabled || settings.statusBarEnabled || settings.morningEnabled;

    return (
        <>
            <fieldset className="settings-phone" disabled={saving}>
                <legend>Notifications</legend>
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
            </fieldset>
            <fieldset className="settings-phone" disabled={saving}>
                <legend>Watch</legend>
                <label className="settings-row">
                    <span>Send weather to watch</span>
                    <input type="checkbox" checked={settings.watchEnabled} onChange={event => save(setWatch(event.target.checked, settings.watchShowsDays))} />
                </label>
                {settings.watchEnabled &&
                    <label className="settings-row">
                        <span>Columns show</span>
                        <select value={settings.watchShowsDays ? 'days' : 'hours'} onChange={event => save(setWatch(true, event.target.value === 'days'))}>
                            <option value="hours">Next hours</option>
                            <option value="days">Next days</option>
                        </select>
                    </label>}
                <p className="settings-note">
                    For the Personal Weather watch face on a Wear OS watch. It shows your default station, sent every 15 minutes, or 30 for a Weather Underground station.
                </p>
            </fieldset>
        </>
    );
}

export default PhoneSettings;
