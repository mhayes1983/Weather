import { useEffect, useState } from 'react';
import { getPhoneSettings, setAlertNotifications, type PhoneSettings } from '../appBridge';

/** The app's switch for NWS alert notifications at the default station. Only the app loads it. */
function PhoneAlerts() {
    const [settings, setSettings] = useState<PhoneSettings>();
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
                // Without the phone's answer the switch stays hidden rather than guessing.
            });

        return () => {
            current = false;
        };
    }, []);

    if (!settings) {
        return null;
    }

    function handleChange(enabled: boolean) {
        setSaving(true);
        setAlertNotifications(enabled)
            .then(setSettings)
            .catch(() => {
                // The switch goes back to what the phone last said.
            })
            .finally(() => setSaving(false));
    }

    return (
        <div className="settings-alerts">
            <label className="settings-row">
                <span>Alert notifications</span>
                <input
                    type="checkbox"
                    checked={settings.alertsEnabled}
                    disabled={saving}
                    onChange={event => handleChange(event.target.checked)}
                />
            </label>
            <p className="settings-note">
                {settings.alertsEnabled && !settings.notificationsAllowed
                    ? "Android isn't letting the app notify. Allow notifications for Personal Weather in the phone's settings."
                    : 'National Weather Service alerts for your default station, checked every 15 minutes, or 30 for a Weather Underground station.'}
            </p>
        </div>
    );
}

export default PhoneAlerts;
