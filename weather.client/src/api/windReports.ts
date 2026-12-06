import { windService } from './radar.ts';

// One station's latest wind, from NOAA's surface observations.
export interface WindReport {
    station: string;
    lat: number;
    lon: number;
    // The time of the reading, in ms since 1970.
    time: number;
    mph: number;
    // Where the wind comes from, in degrees clockwise from north. Missing when calm or variable.
    direction?: number;
    gustMph?: number;
}

export interface WindBand {
    // The lowest speed in this band, in mph.
    from: number;
    label: string;
    // Drawn on the map, which is light in both themes, so the colours never change.
    colour: string;
}

// Sustained wind, banded at the NWS criteria: a Wind Advisory from 31 mph and a High
// Wind Warning from 40.
export const windBands: WindBand[] = [
    { from: 0, label: 'Under 10', colour: '#2b6cb0' },
    { from: 10, label: '10–19', colour: '#2f855a' },
    { from: 20, label: '20–30', colour: '#b7791f' },
    { from: 31, label: '31–39', colour: '#dd6b20' },
    { from: 40, label: '40 or more', colour: '#c53030' },
];

export function windBand(mph: number) {
    return windBands.findLast(band => mph >= band.from) ?? windBands[0];
}

const mphPerKnot = 1.150779;

export function knotsToMph(knots: number) {
    return knots * mphPerKnot;
}

// The service's group of scale-level sublayers, from fewest stations to all of them.
// Each is NOAA's own pick of stations that don't crowd each other at that scale.
export function windLayerForZoom(zoom: number) {
    if (zoom <= 4) {
        return 230;
    }

    if (zoom === 5) {
        return 240;
    }

    return zoom === 6 ? 250 : 260;
}

export interface Area {
    west: number;
    south: number;
    east: number;
    north: number;
}

// A query returns at most this many stations, flagging the rest with
// `exceededTransferLimit`, so larger areas are read a page at a time.
export const windPageSize = 2000;

// Enough for every station in the US and Canada at full detail, and most of the
// world's at the thinner zoomed-out sets. Past this, the page says some are missing.
export const windMaxPages = 3;

// The layers cover the world, so each query asks only for the area around the view.
// Pages are ordered by ID, so each one starts where the last ended.
export function windQueryUrl(layer: number, area: Area, offset = 0) {
    const clamp = (value: number, limit: number) => Math.min(limit, Math.max(-limit, value));
    const envelope = [clamp(area.west, 180), clamp(area.south, 90), clamp(area.east, 180), clamp(area.north, 90)]
        .map(value => value.toFixed(3))
        .join(',');
    const query = new URLSearchParams({
        where: 'windspeed IS NOT NULL',
        geometry: envelope,
        geometryType: 'esriGeometryEnvelope',
        inSR: '4326',
        spatialRel: 'esriSpatialRelIntersects',
        outFields: 'stationname,timeobs,windspeed,winddir,windgust',
        outSR: '4326',
        returnGeometry: 'true',
        orderByFields: 'objectid',
        resultOffset: String(offset),
        resultRecordCount: String(windPageSize),
        f: 'json',
    });

    return `${windService}/${layer}/query?${query}`;
}

interface QueryFeature {
    attributes?: {
        stationname?: unknown;
        timeobs?: unknown;
        windspeed?: unknown;
        winddir?: unknown;
        windgust?: unknown;
    };
    geometry?: { x?: unknown; y?: unknown };
}

function isNumber(value: unknown): value is number {
    return typeof value === 'number' && Number.isFinite(value);
}

export function readWindReports(response: unknown): WindReport[] {
    const features = (response as { features?: QueryFeature[] } | null)?.features;
    if (!Array.isArray(features)) {
        return [];
    }

    const reports: WindReport[] = [];
    for (const { attributes, geometry } of features) {
        const knots = attributes?.windspeed;
        const lon = geometry?.x;
        const lat = geometry?.y;
        if (!isNumber(knots) || knots < 0 || !isNumber(lat) || !isNumber(lon)) {
            continue;
        }

        const direction = attributes?.winddir;
        const gust = attributes?.windgust;
        reports.push({
            station: typeof attributes?.stationname === 'string' ? attributes.stationname : '',
            lat,
            lon,
            time: isNumber(attributes?.timeobs) ? attributes.timeobs : 0,
            mph: knotsToMph(knots),
            // Calm reports come with a direction of 0, which means none.
            ...(isNumber(direction) && knots > 0 ? { direction: direction % 360 } : {}),
            ...(isNumber(gust) && gust > 0 ? { gustMph: knotsToMph(gust) } : {}),
        });
    }

    return reports;
}

// Whether the service left stations out of this page.
export function hasMoreWindReports(response: unknown) {
    return (response as { exceededTransferLimit?: unknown } | null)?.exceededTransferLimit === true;
}

export interface WindReports {
    reports: WindReport[];
    // False when the area held more stations than the pages read.
    complete: boolean;
}

export async function fetchWindReports(layer: number, area: Area, signal: AbortSignal): Promise<WindReports> {
    const reports: WindReport[] = [];
    for (let page = 0; page < windMaxPages; page++) {
        const response = await fetch(windQueryUrl(layer, area, page * windPageSize), { signal });
        if (!response.ok) {
            throw new Error('The wind reports could not be loaded.');
        }

        // ArcGIS reports errors as 200 with an error object, which reads as no features.
        const json: unknown = await response.json();
        if ((json as { error?: unknown } | null)?.error) {
            throw new Error('The wind reports could not be loaded.');
        }

        reports.push(...readWindReports(json));
        if (!hasMoreWindReports(json)) {
            return { reports, complete: true };
        }
    }

    return { reports, complete: false };
}

// Identifies a station's marker across redraws of the same reports.
export function windReportKey(report: WindReport) {
    return `${report.station}|${report.lat}|${report.lon}`;
}

const compass = ['N', 'NE', 'E', 'SE', 'S', 'SW', 'W', 'NW'];

export function compassPoint(direction: number) {
    return compass[Math.round(direction / 45) % 8];
}

// The hover text for a station, such as "KRKD: NE 14 mph, gusts 22 mph, at 1:36 PM".
export function describeWind(report: WindReport) {
    const speed = Math.round(report.mph) === 0
        ? 'calm'
        : `${report.direction === undefined ? 'variable' : compassPoint(report.direction)} ${Math.round(report.mph)} mph`;
    const gust = report.gustMph === undefined ? '' : `, gusts ${Math.round(report.gustMph)} mph`;
    const time = report.time
        ? `, at ${new Date(report.time).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })}`
        : '';

    return `${report.station || 'Station'}: ${speed}${gust}${time}`;
}
