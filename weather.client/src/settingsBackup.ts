/**
 * The app's settings export: every choice this app saves in localStorage. The phone adds setup, its notification
 * settings and the keys, which it reads itself, so they never come through here. Only the app uses it.
 */
export const backupKeys = [
    'theme',
    'unit',
    'defaultStation',
    'savedStations',
    'stationNames',
    'stationCards',
    'stationCharts',
    'stationExtras',
    'snowTowns',
    'snowManual',
    'rainManual',
    'windManual',
] as const;

/** Matches SettingsCrypto.MinPasswordLength in Core. */
export const minPasswordLength = 8;

/** Far beyond any real value, so a damaged file can't fill storage. */
const maxValueLength = 100_000;

export function collectBrowserSettings(storage: Pick<Storage, 'getItem'>) {
    const settings: Record<string, string> = {};
    for (const key of backupKeys) {
        const value = storage.getItem(key);
        if (value !== null) {
            settings[key] = value;
        }
    }

    return settings;
}

/** Only known keys with text values, or null when the file's part isn't an object of them. */
export function readBrowserSettings(value: unknown) {
    if (typeof value !== 'object' || value === null || Array.isArray(value)) {
        return null;
    }

    const settings: Record<string, string> = {};
    for (const [key, item] of Object.entries(value)) {
        if (typeof item !== 'string' || item.length > maxValueLength) {
            return null;
        }

        if ((backupKeys as readonly string[]).includes(key)) {
            settings[key] = item;
        }
    }

    return settings;
}

/** An import replaces every choice: a key the file doesn't have goes back to its default. */
export function applyBrowserSettings(storage: Pick<Storage, 'setItem' | 'removeItem'>, settings: Record<string, string>) {
    for (const key of backupKeys) {
        if (key in settings) {
            storage.setItem(key, settings[key]);
        } else {
            storage.removeItem(key);
        }
    }
}
