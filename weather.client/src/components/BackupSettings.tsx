import { useState, type FormEvent } from 'react';
import { exportSettings } from '../appBridge';
import { collectBrowserSettings, minPasswordLength } from '../settingsBackup';
import SettingsImportForm from './SettingsImportForm';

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

    function handleExport(event: FormEvent) {
        event.preventDefault();
        if (password.length < minPasswordLength) {
            setBackupMessage(`Use a password of at least ${minPasswordLength} characters.`);
            return;
        }

        if (password !== confirm) {
            setBackupMessage("The passwords don't match.");
            return;
        }

        setSaving(true);
        setBackupMessage(undefined);
        exportSettings(collectBrowserSettings(window.localStorage), password)
            .then(result => {
                setBackupMessage(result.ok ? `Saved to Downloads as ${result.fileName}. You'll need the password to import it.` : result.error ?? "The settings couldn't be saved.");
                if (result.ok) {
                    setBackup(undefined);
                    setPassword('');
                    setConfirm('');
                }
            })
            .catch(() => setBackupMessage("The settings couldn't be saved."))
            .finally(() => setSaving(false));
    }

    return (
        <fieldset className="settings-phone" disabled={saving}>
            <legend>Backup</legend>
            <div className="settings-backup">
                <button type="button" aria-expanded={backup === 'export'} onClick={() => startBackup('export')}>Export settings</button>
                <button type="button" aria-expanded={backup === 'import'} onClick={() => startBackup('import')}>Import settings</button>
            </div>
            {backup === 'import' && <SettingsImportForm onCancel={() => startBackup('import')} onBusyChange={setSaving} />}
            {backup === 'export' &&
                <form className="settings-password" onSubmit={handleExport}>
                    <label className="settings-row">
                        <span>Choose a password</span>
                        <input
                            type="password"
                            autoComplete="new-password"
                            minLength={minPasswordLength}
                            value={password}
                            onChange={event => setPassword(event.target.value)}
                            autoFocus
                        />
                    </label>
                    <label className="settings-row">
                        <span>Type it again</span>
                        <input type="password" autoComplete="new-password" value={confirm} onChange={event => setConfirm(event.target.value)} />
                    </label>
                    <div className="settings-backup">
                        <button type="submit">Save to Downloads</button>
                        <button type="button" onClick={() => startBackup('export')}>Cancel</button>
                    </div>
                </form>}
            {backup !== 'import' &&
                <p className="settings-note" role="status">
                    {backupMessage ?? (backup === 'export'
                        ? "The file holds your keys, encrypted with this password. It can't be recovered, so keep it somewhere safe."
                        : 'Your stations, names, layouts, storm towns, settings and keys, in a password-protected file, to set up another phone or this one again.')}
                </p>}
        </fieldset>
    );
}

export default BackupSettings;
