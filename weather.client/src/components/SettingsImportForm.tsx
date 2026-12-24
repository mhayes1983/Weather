import { useState, type FormEvent } from 'react';
import { importSettings } from '../appBridge';
import { applyBrowserSettings, minPasswordLength, readBrowserSettings } from '../settingsBackup';

interface SettingsImportFormProps {
    onCancel: () => void;
    /** Told while a file is being read, so nothing around the form interrupts it. */
    onBusyChange?: (busy: boolean) => void;
}

/**
 * Asks for a settings file's password, then the file. Settings and first-time setup both use it. The password goes to
 * the phone with the request and isn't kept.
 */
function SettingsImportForm({ onCancel, onBusyChange }: SettingsImportFormProps) {
    const [password, setPassword] = useState('');
    const [importing, setImporting] = useState(false);
    const [message, setMessage] = useState<string>();

    function changeImporting(busy: boolean) {
        setImporting(busy);
        onBusyChange?.(busy);
    }

    function handleImport(event: FormEvent) {
        event.preventDefault();
        if (password.length < minPasswordLength) {
            setMessage(`Use a password of at least ${minPasswordLength} characters.`);
            return;
        }

        changeImporting(true);
        setMessage(undefined);
        importSettings(password)
            .then(result => {
                if (!result.ok) {
                    // A cancelled pick keeps the password, so choosing again doesn't mean typing it again.
                    setMessage(result.error ?? undefined);
                    return;
                }

                const browser = readBrowserSettings(result.browser);
                if (!browser) {
                    setMessage("That settings file couldn't be read.");
                    return;
                }

                // The app starts again so every part reads the imported choices. It's loaded from its start page,
                // because the app serves only that, and reloading /settings itself showed "Webpage not available".
                applyBrowserSettings(window.localStorage, browser);
                window.location.replace('/');
            })
            .catch(() => setMessage("That settings file couldn't be read."))
            .finally(() => changeImporting(false));
    }

    return (
        <form className="settings-password" onSubmit={handleImport}>
            <label className="settings-row">
                <span>The file's password</span>
                <input
                    type="password"
                    autoComplete="current-password"
                    minLength={minPasswordLength}
                    value={password}
                    disabled={importing}
                    onChange={event => setPassword(event.target.value)}
                    autoFocus
                />
            </label>
            <div className="settings-backup">
                <button type="submit" disabled={importing}>{importing ? 'Importing…' : 'Choose file'}</button>
                <button type="button" disabled={importing} onClick={onCancel}>Cancel</button>
            </div>
            <p className="settings-note" role="status">
                {message ?? 'Type the password the file was saved with, then choose it.'}
            </p>
        </form>
    );
}

export default SettingsImportForm;
