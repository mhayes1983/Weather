import { useState, type FormEvent } from 'react';
import { exportSettings, importSettings } from '../appBridge';
import { applyBrowserSettings, collectBrowserSettings, readBrowserSettings } from '../settingsBackup';

/** Matches SettingsCrypto.MinPasswordLength in Core. */
const minPasswordLength = 8;

/**
 * Export and import of the app's settings, in a file encrypted with a password the person types. The password goes
 * to the phone with the request and isn't kept. Only the app loads it.
 */
function BackupSettings() {
    const [saving, setSaving] = useState(false);
    const [backupMessage, setBackupMessage] = useState<string>();
    // Export and import each ask for the file's password first.
    const [backup, setBackup] = useState<'export' | 'import'>();
    const [password, setPassword] = useState('');
    const [confirm, setConfirm] = useState('');

    function startBackup(mode: 'export' | 'import') {
        setBackup(current => current === mode ? undefined : mode);
        setPassword('');
        setConfirm('');
        setBackupMessage(undefined);
    }

    function finishBackup(message: string | undefined, done: boolean) {
        setBackupMessage(message);
        if (done) {
            setBackup(undefined);
            setPassword('');
            setConfirm('');
        }
    }

    function handleBackup(event: FormEvent) {
        event.preventDefault();
        if (password.length < minPasswordLength) {
            setBackupMessage(`Use a password of at least ${minPasswordLength} characters.`);
            return;
        }

        if (backup === 'export' && password !== confirm) {
            setBackupMessage("The passwords don't match.");
            return;
        }

        if (backup === 'export') {
            handleExport();
        } else {
            handleImport();
        }
    }

    function handleExport() {
        setSaving(true);
        setBackupMessage(undefined);
        exportSettings(collectBrowserSettings(window.localStorage), password)
            .then(result => finishBackup(result.ok ? `Saved to Downloads as ${result.fileName}. You'll need the password to import it.` : result.error ?? "The settings couldn't be saved.", result.ok))
            .catch(() => setBackupMessage("The settings couldn't be saved."))
            .finally(() => setSaving(false));
    }

    function handleImport() {
        setSaving(true);
        setBackupMessage(undefined);
        importSettings(password)
            .then(result => {
                if (!result.ok) {
                    // A cancelled pick keeps the password, so choosing again doesn't mean typing it again.
                    setBackupMessage(result.error ?? undefined);
                    return;
                }

                const browser = readBrowserSettings(result.browser);
                if (!browser) {
                    setBackupMessage("That settings file couldn't be read.");
                    return;
                }

                // The app starts again so every part reads the imported choices. It's loaded from its start page,
                // because the app serves only that, and reloading /settings itself showed "Webpage not available".
                applyBrowserSettings(window.localStorage, browser);
                window.location.replace('/');
            })
            .catch(() => setBackupMessage("That settings file couldn't be read."))
            .finally(() => setSaving(false));
    }

    return (
        <fieldset className="settings-phone" disabled={saving}>
            <legend>Backup</legend>
            <div className="settings-backup">
                <button type="button" aria-expanded={backup === 'export'} onClick={() => startBackup('export')}>Export settings</button>
                <button type="button" aria-expanded={backup === 'import'} onClick={() => startBackup('import')}>Import settings</button>
            </div>
            {backup &&
                <form className="settings-password" onSubmit={handleBackup}>
                    <label className="settings-row">
                        <span>{backup === 'export' ? 'Choose a password' : "The file's password"}</span>
                        <input
                            type="password"
                            autoComplete={backup === 'export' ? 'new-password' : 'current-password'}
                            minLength={minPasswordLength}
                            value={password}
                            onChange={event => setPassword(event.target.value)}
                            autoFocus
                        />
                    </label>
                    {backup === 'export' &&
                        <label className="settings-row">
                            <span>Type it again</span>
                            <input type="password" autoComplete="new-password" value={confirm} onChange={event => setConfirm(event.target.value)} />
                        </label>}
                    <div className="settings-backup">
                        <button type="submit">{backup === 'export' ? 'Save to Downloads' : 'Choose file'}</button>
                        <button type="button" onClick={() => startBackup(backup)}>Cancel</button>
                    </div>
                </form>}
            <p className="settings-note" role="status">
                {backupMessage ?? (backup === 'export'
                    ? "The file holds your keys, encrypted with this password. It can't be recovered, so keep it somewhere safe."
                    : backup === 'import'
                        ? 'Type the password the file was saved with, then choose it.'
                        : 'Your stations, names, layouts, storm towns, settings and keys, in a password-protected file, to set up another phone or this one again.')}
            </p>
        </fieldset>
    );
}

export default BackupSettings;
