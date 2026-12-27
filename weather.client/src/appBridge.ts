// Only runs in the Android app (vite --mode app). There's no server there, so /api calls go to .NET on the phone.

export const isApp = import.meta.env.MODE === 'app';

export const appName = isApp ? 'Personal Weather' : 'Weather';

export interface SetupStation {
    id: string;
    name: string;
    selected: boolean;
}

import type { AmbientDeviceChoice, AmbientStationSetting } from './ambientSetup';

export type { AmbientDeviceChoice, AmbientStationSetting };

export const primaryAmbientAccount = 'primary';

export interface SetupState {
    complete: boolean;
    zip: string | null;
    hasWeatherUnderground: boolean;
    hasAmbientWeather: boolean;
    hasWeatherApi: boolean;
    hasAirNow: boolean;
    hasMetNorway: boolean;
    hasPirateWeather: boolean;
    hasVisualCrossing: boolean;
    hasTomorrowIo: boolean;
    stations: SetupStation[];
    // The version shown in the Android app, such as 1.3.
    appVersion: string;
    /** Accounts with saved keys. The keys themselves never come back. */
    ambientAccounts: { id: string }[];
    ambientStations: AmbientStationSetting[];
}

/** A null ID is a new account. Null keys keep the saved ones. */
export interface SetupAmbientKeys {
    id: string | null;
    apiKey: string | null;
    applicationKey: string | null;
    remove: boolean;
}

export interface SetupRequest {
    zip: string;
    weatherUndergroundKey: string | null;
    weatherApiKey: string | null;
    airNowKey: string | null;
    metNorwayUserAgent: string | null;
    pirateWeatherKey: string | null;
    visualCrossingKey: string | null;
    tomorrowIoKey: string | null;
    stationIds: string[];
    ambientAccounts: SetupAmbientKeys[];
    ambientStations: AmbientStationSetting[];
}

export type KeyCheckResult = 'Valid' | 'Invalid' | 'CouldNotCheck';

interface HybridWebView {
    InvokeDotNet(method: string, args?: unknown[]): Promise<unknown>;
}

declare global {
    interface Window {
        HybridWebView: HybridWebView;
        __appBack?: () => boolean;
    }
}

let setupState: SetupState | undefined;

export function currentSetup() {
    return setupState;
}

export interface PhoneSettings {
    alertsEnabled: boolean;
    notificationsAllowed: boolean;
    statusBarEnabled: boolean;
    morningEnabled: boolean;
    /** HH:mm in the phone's local time. */
    morningTime: string;
    /** Whether the watch is sent the weather, and whether its columns show days rather than hours. */
    watchEnabled: boolean;
    watchShowsDays: boolean;
}

/**
 * The widget and background refresh run outside the WebView, so they can't read localStorage: the phone is
 * told the default station, the name given to it in this app (display only) and the unit whenever they change.
 */
export function setPhoneDisplay(stationId: string, stationName: string | null, unit: string) {
    return window.HybridWebView.InvokeDotNet('SetPhoneDisplay', [stationId, stationName, unit]);
}

export async function getPhoneSettings() {
    return JSON.parse(await window.HybridWebView.InvokeDotNet('GetPhoneSettings') as string) as PhoneSettings;
}

async function setPhoneSetting(method: string, args: string[]) {
    return JSON.parse(await window.HybridWebView.InvokeDotNet(method, args) as string) as PhoneSettings;
}

/** Turning any of these on asks Android for permission to notify, if it hasn't been given. */
export function setAlertNotifications(enabled: boolean) {
    return setPhoneSetting('SetAlertNotifications', [String(enabled)]);
}

export function setStatusBar(enabled: boolean) {
    return setPhoneSetting('SetStatusBar', [String(enabled)]);
}

export function setMorningSummary(enabled: boolean, time: string) {
    return setPhoneSetting('SetMorningSummary', [String(enabled), time]);
}

/** Turning the watch off removes what was sent to it. */
export function setWatch(enabled: boolean, showsDays: boolean) {
    return setPhoneSetting('SetWatch', [String(enabled), String(showsDays)]);
}

export interface UpdateStatus {
    state: 'Idle' | 'Checking' | 'Current' | 'Available' | 'Downloading' | 'Ready' | 'Failed';
    installedVersion: string;
    newVersion: string | null;
    /** The new version's page on GitHub. */
    pageUrl: string | null;
    percent: number;
    message: string | null;
    notifyEnabled: boolean;
    notificationsAllowed: boolean;
    watchEnabled: boolean;
}

async function callUpdater(method: string, args: string[] = []) {
    return JSON.parse(await window.HybridWebView.InvokeDotNet(method, args) as string) as UpdateStatus;
}

export function getUpdateStatus() {
    return callUpdater('GetUpdateStatus');
}

/** Starts a check and returns at once. The status says how it's going. */
export function checkForUpdate() {
    return callUpdater('CheckForUpdate');
}

/** Starts downloading the version the last check found, then opens Android's installer. Returns at once. */
export function installUpdate() {
    return callUpdater('InstallUpdate');
}

export function setUpdateNotifications(enabled: boolean) {
    return callUpdater('SetUpdateNotifications', [String(enabled)]);
}

/** Asks for approximate location once and returns its ZIP code, or why there isn't one. */
export async function getLocationZip() {
    return JSON.parse(await window.HybridWebView.InvokeDotNet('GetLocationZip') as string) as { zip: string | null; error: string | null };
}

/**
 * Saves this app's choices, setup, the phone settings and the keys to a file in Downloads, encrypted with the password.
 * The phone adds the keys itself, so they never reach the page, and the password goes no further than the phone and
 * isn't kept.
 */
export async function exportSettings(browser: Record<string, string>, password: string) {
    const result = await window.HybridWebView.InvokeDotNet('ExportSettings', [JSON.stringify(browser), password]);
    return JSON.parse(result as string) as { ok: boolean; fileName: string | null; error: string | null };
}

/** Not ok without an error means the pick was cancelled. The browser part is checked again before it's written. */
export async function importSettings(password: string) {
    const result = await window.HybridWebView.InvokeDotNet('ImportSettings', [password]);
    return JSON.parse(result as string) as { ok: boolean; error: string | null; browser: unknown };
}

/** The wallpaper's tones on Android 12 and later, else null. */
export async function getDynamicColors() {
    return JSON.parse(await window.HybridWebView.InvokeDotNet('GetDynamicColors') as string) as Record<string, string> | null;
}

export function getSetupState() {
    return window.HybridWebView.InvokeDotNet('GetSetupState').then(result => JSON.parse(result as string) as SetupState);
}

export function checkWeatherUnderground(apiKey: string) {
    return window.HybridWebView.InvokeDotNet('CheckWeatherUnderground', [apiKey]) as Promise<KeyCheckResult>;
}

export function checkAmbientWeather(apiKey: string, applicationKey: string) {
    return window.HybridWebView.InvokeDotNet('CheckAmbientWeather', [apiKey, applicationKey]) as Promise<KeyCheckResult>;
}

/** Null when an account's keys can't be read or checked. */
export async function listAmbientStations(accounts: SetupAmbientKeys[]) {
    const result = await window.HybridWebView.InvokeDotNet('ListAmbientStations', [JSON.stringify(accounts)]);
    return JSON.parse(result as string) as AmbientDeviceChoice[] | null;
}

export function checkWeatherApi(apiKey: string) {
    return window.HybridWebView.InvokeDotNet('CheckWeatherApi', [apiKey]) as Promise<KeyCheckResult>;
}

export function checkAirNow(apiKey: string) {
    return window.HybridWebView.InvokeDotNet('CheckAirNow', [apiKey]) as Promise<KeyCheckResult>;
}

export type ForecastService = 'MetNorway' | 'PirateWeather' | 'VisualCrossing' | 'TomorrowIo';

/** MET Norway checks the app name and contact typed; the others check a key. */
export function checkForecastService(service: ForecastService, value: string) {
    return window.HybridWebView.InvokeDotNet(`Check${service}`, [value]) as Promise<KeyCheckResult>;
}

export async function saveSetup(request: SetupRequest) {
    const result = await window.HybridWebView.InvokeDotNet('SaveSetup', [JSON.stringify(request)]);
    return JSON.parse(result as string) as { ok: boolean; error: string | null };
}

function loadBridgeScript() {
    return new Promise<void>((resolve, reject) => {
        const script = document.createElement('script');
        script.src = '/_framework/hybridwebview.js';
        script.onload = () => resolve();
        script.onerror = () => reject(new Error('The app bridge could not be loaded.'));
        document.head.append(script);
    });
}

function callApi(url: string, signal?: AbortSignal | null) {
    return new Promise<Response>((resolve, reject) => {
        const abort = () => reject(new DOMException('The request was aborted.', 'AbortError'));
        if (signal?.aborted) {
            abort();
            return;
        }

        // .NET can't be stopped part way, so an aborted caller just stops waiting.
        signal?.addEventListener('abort', abort, { once: true });

        window.HybridWebView.InvokeDotNet('Api', [url])
            .then(result => {
                const text = result as string;
                const separator = text.indexOf('\n');
                resolve(new Response(text.slice(separator + 1), {
                    status: Number(text.slice(0, separator)),
                    headers: { 'Content-Type': 'application/json' },
                }));
            })
            .catch(reject);
    });
}

function routeApiCalls() {
    const browserFetch = window.fetch.bind(window);

    window.fetch = (input, init) => {
        if (typeof input === 'string' && input.startsWith('/api/')) {
            return callApi(input, init?.signal);
        }

        return browserFetch(input, init);
    };
}

// A page from another site would load inside the app, with no way back and access to the bridge.
function openLinksInBrowser() {
    document.addEventListener('click', event => {
        const link = event.target instanceof Element ? event.target.closest('a[href]') : null;
        if (link instanceof HTMLAnchorElement && link.origin !== window.location.origin) {
            event.preventDefault();
            void window.HybridWebView.InvokeDotNet('OpenLink', [link.href]);
        }
    }, true);
}

// The Back button: close the menu, then go back a page, then leave the app.
function handleBack() {
    const dialog = document.querySelector<HTMLDialogElement>('dialog[open]');
    if (dialog) {
        dialog.close();
        return true;
    }

    if (window.location.pathname !== '/' && window.history.length > 1) {
        window.history.back();
        return true;
    }

    return false;
}

export async function startAppBridge() {
    await loadBridgeScript();
    routeApiCalls();
    openLinksInBrowser();
    window.__appBack = handleBack;
    setupState = await getSetupState();
}
