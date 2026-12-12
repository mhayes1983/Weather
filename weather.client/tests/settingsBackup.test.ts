import assert from 'node:assert/strict';
import { test } from 'node:test';
import { applyBrowserSettings, backupKeys, collectBrowserSettings, readBrowserSettings } from '../src/settingsBackup.ts';

function memoryStorage(initial: Record<string, string> = {}) {
    const values = new Map(Object.entries(initial));
    return {
        values,
        getItem: (key: string) => values.get(key) ?? null,
        setItem: (key: string, value: string) => void values.set(key, value),
        removeItem: (key: string) => void values.delete(key),
    };
}

test('collects only the saved choices that are set', () => {
    const storage = memoryStorage({ theme: 'dark', unit: 'C', other: 'x' });

    assert.deepEqual(collectBrowserSettings(storage), { theme: 'dark', unit: 'C' });
});

test('reads known keys and skips unknown ones', () => {
    assert.deepEqual(readBrowserSettings({ theme: 'light', somethingElse: 'x' }), { theme: 'light' });
});

test('rejects anything but an object of text', () => {
    assert.equal(readBrowserSettings(null), null);
    assert.equal(readBrowserSettings(['theme']), null);
    assert.equal(readBrowserSettings('theme'), null);
    assert.equal(readBrowserSettings({ theme: 3 }), null);
    assert.equal(readBrowserSettings({ savedStations: 'x'.repeat(100_001) }), null);
});

test('an import replaces every choice, clearing those the file lacks', () => {
    const storage = memoryStorage({ theme: 'dark', snowTowns: '{"added":[]}', other: 'kept' });

    applyBrowserSettings(storage, { unit: 'C' });

    assert.deepEqual(Object.fromEntries(storage.values), { unit: 'C', other: 'kept' });
});

test('every key round-trips', () => {
    const all = Object.fromEntries(backupKeys.map(key => [key, `value of ${key}`]));
    const target = memoryStorage();

    applyBrowserSettings(target, readBrowserSettings(JSON.parse(JSON.stringify(collectBrowserSettings(memoryStorage(all)))))!);

    assert.deepEqual(Object.fromEntries(target.values), all);
});
