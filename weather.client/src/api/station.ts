export type StationStatus = 'Ok' | 'Offline' | 'NeedsKey' | 'Error';
export type StationHistoryRange = 'Last24Hours' | 'Today';

export interface StationReading {
    stationName: string | null;
    observedAt: string;
    temperatureF: number | null;
    feelsLikeF: number | null;
    dewPointF: number | null;
    humidityPercent: number | null;
    indoorTemperatureF: number | null;
    indoorHumidityPercent: number | null;
    windSpeedMph: number | null;
    windGustMph: number | null;
    windDirectionDegrees: number | null;
    maxDailyGustMph: number | null;
    pressureInHg: number | null;
    rainRateInPerHour: number | null;
    eventRainIn: number | null;
    dailyRainIn: number | null;
    weeklyRainIn: number | null;
    monthlyRainIn: number | null;
    yearlyRainIn: number | null;
    lastRain: string | null;
    uvIndex: number | null;
    solarRadiationWm2: number | null;
    batteryLow: boolean | null;
    // Only Ambient Weather stations fill these, and add-on sensors appear only when fitted.
    windSpeedAvg2mMph?: number | null;
    windDirectionAvg2mDegrees?: number | null;
    windSpeedAvg10mMph?: number | null;
    windDirectionAvg10mDegrees?: number | null;
    windGustDirectionDegrees?: number | null;
    rain24HourIn?: number | null;
    totalRainIn?: number | null;
    extraSensors?: ExtraSensor[];
    soilSensors?: SoilSensor[];
    leakSensors?: LeakSensor[];
    airQuality?: AirQuality | null;
    lightning?: Lightning | null;
    /** Names of other sensors whose batteries are low, such as "rain gauge". */
    lowBatteries?: string[];
}

export interface ExtraSensor {
    channel: number;
    temperatureF: number | null;
    humidityPercent: number | null;
    batteryLow: boolean | null;
}

export interface SoilSensor {
    channel: number;
    temperatureF: number | null;
    moisturePercent: number | null;
}

export interface LeakSensor {
    channel: number;
    leak: boolean;
}

export interface AirQuality {
    pm25: number | null;
    pm25Avg24h: number | null;
    indoorPm25: number | null;
    /** Ambient has no outdoor AQI, only one worked out from indoor PM2.5. */
    indoorAqi: number | null;
    co2Ppm: number | null;
    indoorCo2Ppm: number | null;
}

export interface Lightning {
    strikesToday: number | null;
    strikesLastHour: number | null;
    lastStrike: string | null;
    lastDistanceMi: number | null;
}

export interface StationHistoryPoint {
    time: string;
    temperatureF: number | null;
    windSpeedMph: number | null;
    windGustMph: number | null;
    pressureInHg: number | null;
    rainRateInPerHour: number | null;
    humidityPercent?: number | null;
    dewPointF?: number | null;
    uvIndex?: number | null;
    solarRadiationWm2?: number | null;
    indoorTemperatureF?: number | null;
}

export interface StationSummary {
    id: string;
    name: string;
    /** Starts the Temperature Forecast page on this ZIP. A looked-up station keeps the ZIP it was found by. */
    zip?: string | null;
}

export interface CurrentSky {
    conditions: string;
    icon: string;
}

/** Degree days use the trends' high and low, so they cover the charts' range. */
export interface StationDerived {
    wetBulbF: number | null;
    cloudBaseFt: number | null;
    heatingDegreeDays: number | null;
    coolingDegreeDays: number | null;
    /** Only from May to September. */
    growingDegreeDays: number | null;
}

export interface StationWeekHistory {
    status: StationStatus;
    message: string | null;
    generatedAt: string;
    history: StationHistoryPoint[];
    historyMaxGapMinutes: number;
}

export type PressureTrend = 'RisingRapidly' | 'Rising' | 'Steady' | 'Falling' | 'FallingRapidly';

/** The high and low cover the history's range, and the pressure change is over 3 hours. */
export interface StationTrends {
    highF: number | null;
    highAt: string | null;
    lowF: number | null;
    lowAt: string | null;
    pressureChangeInHg: number | null;
    pressureTrend: PressureTrend | null;
}

export interface StationReport {
    status: StationStatus;
    message: string | null;
    generatedAt: string;
    source: string;
    current: StationReading | null;
    history: StationHistoryPoint[];
    historyRange: StationHistoryRange;
    historyMessage: string | null;
    modelled: boolean;
    historyMaxGapMinutes: number;
    sky: CurrentSky | null;
    trends: StationTrends | null;
    derived?: StationDerived | null;
}

export interface StationMatch {
    id: string;
    name: string;
    distanceMi: number | null;
}

export type StationLookupSource = 'nearest' | 'open-meteo';

/**
 * The site limits looked-up stations per address (429), and its message says when to try again, so it's shown
 * in place of the general one.
 */
async function stationError(response: Response, fallback: string) {
    if (response.status === 429) {
        const problem = await response.json().catch(() => null) as { detail?: string } | null;
        return new Error(problem?.detail ?? 'Too many new stations from this address. Try again later.');
    }

    return new Error(fallback);
}

export async function lookUpStation(query: string, source: StationLookupSource, signal: AbortSignal): Promise<StationMatch> {
    const sourceQuery = source === 'open-meteo' ? '&source=open-meteo' : '';
    const response = await fetch(`/api/stations/lookup?q=${encodeURIComponent(query)}${sourceQuery}`, { signal });
    if (!response.ok) {
        const problem = await response.json().catch(() => null) as { detail?: string } | null;
        throw new Error(problem?.detail ?? 'The station lookup failed.');
    }

    return await response.json() as StationMatch;
}

export async function fetchStations(signal: AbortSignal): Promise<StationSummary[]> {
    const response = await fetch('/api/stations', { signal });
    if (!response.ok) {
        throw new Error('The station list could not be loaded.');
    }

    return await response.json() as StationSummary[];
}

/** The last 7 days, asked for only when shown, so the minute refresh stays small. */
export async function fetchStationWeek(id: string, signal: AbortSignal): Promise<StationWeekHistory> {
    const response = await fetch(`/api/station/history?id=${encodeURIComponent(id)}`, { signal });
    if (!response.ok) {
        throw await stationError(response, 'The 7-day history could not be loaded.');
    }

    return await response.json() as StationWeekHistory;
}

export async function fetchStation(id: string, signal: AbortSignal): Promise<StationReport> {
    const response = await fetch(`/api/station?id=${encodeURIComponent(id)}`, { signal });
    if (!response.ok) {
        throw await stationError(response, 'The station data could not be loaded.');
    }

    return await response.json() as StationReport;
}
