import { useEffect, useState } from 'react';
import {
    checkForUpdate,
    getUpdateStatus,
    installUpdate,
    setUpdateNotifications,
    type UpdateStatus,
} from '../appBridge';

const pollMs = 500;

/**
 * New versions of the app, from its GitHub releases. The phone does the work and carries on if this closes, so this
 * only shows where it has got to. Only the app loads it.
 */
function UpdateSettings() {
    const [status, setStatus] = useState<UpdateStatus>();
    const busy = status?.state === 'Checking' || status?.state === 'Downloading';

    useEffect(() => {
        let current = true;
        const load = () => {
            getUpdateStatus()
                .then(loaded => {
                    if (current) {
                        setStatus(loaded);
                    }
                })
                .catch(() => {
                    // Without the phone's answer the section stays hidden, or as it last was.
                });
        };

        // The daily check can find a version while the app is in the background, and its notification returns here.
        const reload = () => {
            if (!document.hidden) {
                load();
            }
        };

        load();
        document.addEventListener('visibilitychange', reload);
        const timer = busy ? window.setInterval(load, pollMs) : undefined;
        return () => {
            current = false;
            document.removeEventListener('visibilitychange', reload);
            window.clearInterval(timer);
        };
    }, [busy]);

    if (!status) {
        return null;
    }

    function run(change: Promise<UpdateStatus>) {
        change
            .then(setStatus)
            .catch(() => {
                // The section stays as the phone last said.
            });
    }

    const found = status.newVersion !== null && status.state !== 'Checking';

    return (
        <fieldset className="settings-phone">
            <legend>Updates</legend>
            <p className="settings-update" role="status">{describe(status)}</p>
            {status.state === 'Downloading' && <progress className="settings-progress" max={100} value={status.percent} aria-label="Download" />}
            <div className="settings-backup">
                {found &&
                    <button type="button" disabled={busy} onClick={() => run(installUpdate())}>
                        {status.state === 'Ready' ? 'Install' : 'Download and install'}
                    </button>}
                <button type="button" disabled={busy} onClick={() => run(checkForUpdate())}>Check for updates</button>
            </div>
            {status.message && <p className="settings-note" role="alert">{status.message}</p>}
            {found && status.pageUrl && <a className="settings-link" href={status.pageUrl}>What's new in {status.newVersion}</a>}
            <label className="settings-row">
                <span>Notify me about new versions</span>
                <input type="checkbox" checked={status.notifyEnabled} onChange={event => run(setUpdateNotifications(event.target.checked))} />
            </label>
            <p className="settings-note">
                {status.notifyEnabled && !status.notificationsAllowed
                    ? "Android isn't letting the app notify. Allow notifications for Personal Weather in the phone's settings."
                    : 'New versions come from GitHub, checked once a day while this is on. Nothing is downloaded until you ask, and Android checks with you before installing.'}
            </p>
            {status.watchEnabled &&
                <p className="settings-note">
                    The watch app and watch face are updated separately, with files from the same <a href="https://github.com/mhayes1983/Weather/releases/latest">GitHub release</a>.
                </p>}
        </fieldset>
    );
}

function describe(status: UpdateStatus) {
    switch (status.state) {
        case 'Checking':
            return 'Checking for updates…';
        case 'Current':
            return `Version ${status.installedVersion} is the latest.`;
        case 'Available':
            return `Version ${status.newVersion} is available. You have ${status.installedVersion}.`;
        case 'Downloading':
            return `Downloading version ${status.newVersion}: ${status.percent}%`;
        case 'Ready':
            return `Version ${status.newVersion} is downloaded.`;
        default:
            return `You have version ${status.installedVersion}.`;
    }
}

export default UpdateSettings;
