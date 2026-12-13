type Status = 'Ok' | 'NeedsKey' | 'Error';

/** Times are local with their offset, read as text so the browser's time zone never moves them. */
export interface NowcastReport {
    stationName: string;
    status: Status;
    message: string | null;
    kind: 'None' | 'Starting' | 'Stopping' | 'Continuing';
    precipitation: 'Rain' | 'Snow' | 'Mixed' | null;
    intensity: 'Light' | 'Moderate' | 'Heavy' | null;
    at: string | null;
}

/** Category runs 1 Good to 6 Hazardous. */
export interface AirReading {
    aqi: number;
    category: number;
    categoryName: string;
    pollutant: string | null;
    modelled: boolean;
    area: string | null;
    observedAt: string | null;
}

export interface AirHour {
    time: string;
    aqi: number;
    category: number;
}

export interface AirForecastDay {
    date: string;
    aqi: number | null;
    category: number;
    categoryName: string;
    pollutant: string | null;
    actionDay: boolean;
}

export interface AirReport {
    stationName: string;
    status: Status;
    message: string | null;
    current: AirReading | null;
    hours: AirHour[];
    forecast: AirForecastDay[];
}

export interface AuroraReport {
    stationName: string;
    status: Status;
    message: string | null;
    tonightKp: number | null;
    kpNeeded: number | null;
    possibleTonight: boolean;
    night: boolean;
    chanceNow: number | null;
}

export type FloodCategory = 'no_flooding' | 'action' | 'minor' | 'moderate' | 'major' | 'not_defined';

export interface RiverStages {
    action: number | null;
    minor: number | null;
    moderate: number | null;
    major: number | null;
}

export interface RiverCrest {
    stageFt: number | null;
    flowCfs: number | null;
    at: string;
    category: FloodCategory | null;
}

export interface RiverGauge {
    id: string;
    name: string;
    miles: number;
    stageFt: number | null;
    flowCfs: number | null;
    observedAt: string;
    category: FloodCategory;
    stages: RiverStages | null;
    crest: RiverCrest | null;
}

export interface RiverReport {
    stationName: string;
    status: Status;
    message: string | null;
    gauges: RiverGauge[];
}

async function fetchReport<T>(path: string, station: string, signal: AbortSignal): Promise<T> {
    const response = await fetch(`/api/${path}?station=${encodeURIComponent(station)}`, { signal });
    if (!response.ok) {
        throw new Error(`The ${path} report could not be loaded.`);
    }

    return await response.json() as T;
}

export const fetchNowcast = (station: string, signal: AbortSignal) => fetchReport<NowcastReport>('nowcast', station, signal);
export const fetchAir = (station: string, signal: AbortSignal) => fetchReport<AirReport>('air', station, signal);
export const fetchAurora = (station: string, signal: AbortSignal) => fetchReport<AuroraReport>('aurora', station, signal);
export const fetchRivers = (station: string, signal: AbortSignal) => fetchReport<RiverReport>('rivers', station, signal);
