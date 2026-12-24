import { alertTime } from '../localTime.ts';
import type { Area } from './windReports.ts';

// The NWS warnings, watches and advisories on the lightning map: what each shaded area is, for its label and the key.
// The picture and these details come from the same service, so they always agree.
export const hazardService = 'https://mapservices.weather.noaa.gov/eventdriven/rest/services/WWA/watch_warn_adv/MapServer';

// Every current warning, watch and advisory. Layer 0 holds only the short-fused warnings.
export const hazardLayer = '1';

// The colour of each kind, from the most urgent, as the NWS lists them at weather.gov/help-map. Where areas overlap
// the map draws the first one here. The colours are the map image's own, so they're the same in both themes.
const kinds = new Map<string, string>([
    ['Tsunami Warning', '#fd6347'],
    ['Tornado Warning', '#ff0000'],
    ['Extreme Wind Warning', '#ff8c00'],
    ['Severe Thunderstorm Warning', '#ffa500'],
    ['Flash Flood Warning', '#8b0000'],
    ['Flash Flood Statement', '#8b0000'],
    ['Severe Weather Statement', '#00ffff'],
    ['Shelter In Place Warning', '#fa8072'],
    ['Evacuation Immediate', '#7fff00'],
    ['Civil Danger Warning', '#ffb6c1'],
    ['Nuclear Power Plant Warning', '#4b0082'],
    ['Radiological Hazard Warning', '#4b0082'],
    ['Hazardous Materials Warning', '#4b0082'],
    ['Fire Warning', '#a0522d'],
    ['Civil Emergency Message', '#ffb6c1'],
    ['Law Enforcement Warning', '#c0c0c0'],
    ['Storm Surge Warning', '#b524f7'],
    ['Hurricane Force Wind Warning', '#cd5c5c'],
    ['Hurricane Warning', '#dc143c'],
    ['Typhoon Warning', '#dc143c'],
    ['Special Marine Warning', '#ffa500'],
    ['Blizzard Warning', '#ff4500'],
    ['Snow Squall Warning', '#c71585'],
    ['Ice Storm Warning', '#8b008b'],
    ['Heavy Freezing Spray Warning', '#00bfff'],
    ['Winter Storm Warning', '#ff69b4'],
    ['Lake Effect Snow Warning', '#008b8b'],
    ['Dust Storm Warning', '#ffe4c4'],
    ['Blowing Dust Warning', '#ffe4c4'],
    ['High Wind Warning', '#daa520'],
    ['Tropical Storm Warning', '#b22222'],
    ['Storm Warning', '#9400d3'],
    ['Tsunami Advisory', '#d2691e'],
    ['Tsunami Watch', '#ff00ff'],
    ['Avalanche Warning', '#1e90ff'],
    ['Earthquake Warning', '#8b4513'],
    ['Volcano Warning', '#2f4f4f'],
    ['Ashfall Warning', '#a9a9a9'],
    ['Flood Warning', '#00ff00'],
    ['Coastal Flood Warning', '#228b22'],
    ['Lakeshore Flood Warning', '#228b22'],
    ['Ashfall Advisory', '#696969'],
    ['High Surf Warning', '#228b22'],
    ['Extreme Heat Warning', '#c71585'],
    ['Tornado Watch', '#ffff00'],
    ['Severe Thunderstorm Watch', '#db7093'],
    ['Flash Flood Watch', '#2e8b57'],
    ['Gale Warning', '#dda0dd'],
    ['Flood Statement', '#00ff00'],
    ['Extreme Cold Warning', '#0000ff'],
    ['Freeze Warning', '#483d8b'],
    ['Red Flag Warning', '#ff1493'],
    ['Storm Surge Watch', '#db7ff7'],
    ['Hurricane Watch', '#ff00ff'],
    ['Hurricane Force Wind Watch', '#9932cc'],
    ['Typhoon Watch', '#ff00ff'],
    ['Tropical Storm Watch', '#f08080'],
    ['Storm Watch', '#ffe4b5'],
    ['Tropical Cyclone Local Statement', '#ffe4b5'],
    ['Winter Weather Advisory', '#7b68ee'],
    ['Avalanche Advisory', '#cd853f'],
    ['Cold Weather Advisory', '#afeeee'],
    ['Heat Advisory', '#ff7f50'],
    ['Flood Advisory', '#00ff7f'],
    ['Coastal Flood Advisory', '#7cfc00'],
    ['Lakeshore Flood Advisory', '#7cfc00'],
    ['High Surf Advisory', '#ba55d3'],
    ['Dense Fog Advisory', '#708090'],
    ['Dense Smoke Advisory', '#f0e68c'],
    ['Small Craft Advisory', '#d8bfd8'],
    ['Brisk Wind Advisory', '#d8bfd8'],
    ['Hazardous Seas Warning', '#d8bfd8'],
    ['Dust Advisory', '#bdb76b'],
    ['Blowing Dust Advisory', '#bdb76b'],
    ['Lake Wind Advisory', '#d2b48c'],
    ['Wind Advisory', '#d2b48c'],
    ['Frost Advisory', '#6495ed'],
    ['Freezing Fog Advisory', '#008080'],
    ['Freezing Spray Advisory', '#00bfff'],
    ['Low Water Advisory', '#a52a2a'],
    ['Local Area Emergency', '#c0c0c0'],
    ['Winter Storm Watch', '#4682b4'],
    ['Rip Current Statement', '#40e0d0'],
    ['Beach Hazards Statement', '#40e0d0'],
    ['Gale Watch', '#ffc0cb'],
    ['Avalanche Watch', '#f4a460'],
    ['Hazardous Seas Watch', '#483d8b'],
    ['Heavy Freezing Spray Watch', '#bc8f8f'],
    ['Flood Watch', '#2e8b57'],
    ['Coastal Flood Watch', '#66cdaa'],
    ['Lakeshore Flood Watch', '#66cdaa'],
    ['High Wind Watch', '#b8860b'],
    ['Extreme Heat Watch', '#800000'],
    ['Extreme Cold Watch', '#5f9ea0'],
    ['Freeze Watch', '#00ffff'],
    ['Fire Weather Watch', '#ffdead'],
    ['Extreme Fire Danger', '#e9967a'],
    ['911 Telephone Outage', '#c0c0c0'],
    ['Coastal Flood Statement', '#6b8e23'],
    ['Lakeshore Flood Statement', '#6b8e23'],
    ['Special Weather Statement', '#ffe4b5'],
    ['Marine Weather Statement', '#ffefd5'],
    ['Air Quality Alert', '#808080'],
    ['Air Stagnation Advisory', '#808080'],
    ['Hazardous Weather Outlook', '#eee8aa'],
    ['Hydrologic Outlook', '#90ee90'],
    ['Short Term Forecast', '#98fb98'],
    ['Administrative Message', '#c0c0c0'],
    ['Test', '#f0ffff'],
    ['Child Abduction Emergency', '#ffffff'],
    ['Blue Alert', '#ffffff'],
]);

const unknownColour = '#808080';

export function hazardColour(name: string) {
    return kinds.get(name) ?? unknownColour;
}

const ranks = new Map([...kinds.keys()].map((name, index) => [name, index]));

// A kind the list doesn't have still shows, after the rest.
function byUrgency(a: string, b: string) {
    return (ranks.get(a) ?? ranks.size) - (ranks.get(b) ?? ranks.size) || a.localeCompare(b);
}

type Ring = [number, number][];

export interface Hazard {
    name: string;
    // Local to the area, with its offset, as issued. Without an end, it lasts until it's cancelled or updated.
    starts?: string;
    ends?: string;
    rings: Ring[];
    area: Area;
}

// A query returns at most this many, flagging the rest with `exceededTransferLimit`.
export const hazardLimit = 4000;

// Asks for the areas around the view, with outlines simplified to about a pixel, which is a small part of their size.
export function hazardQueryUrl(area: Area, zoom: number) {
    const clamp = (value: number, limit: number) => Math.min(limit, Math.max(-limit, value));
    const query = new URLSearchParams({
        where: '1=1',
        geometry: [clamp(area.west, 180), clamp(area.south, 90), clamp(area.east, 180), clamp(area.north, 90)]
            .map(value => value.toFixed(3))
            .join(','),
        geometryType: 'esriGeometryEnvelope',
        inSR: '4326',
        spatialRel: 'esriSpatialRelIntersects',
        outFields: 'prod_type,onset,ends',
        outSR: '4326',
        returnGeometry: 'true',
        maxAllowableOffset: (360 / (256 * 2 ** zoom)).toFixed(4),
        geometryPrecision: '3',
        resultRecordCount: String(hazardLimit),
        f: 'json',
    });

    return `${hazardService}/${hazardLayer}/query?${query}`;
}

interface HazardFeature {
    attributes?: { prod_type?: unknown; onset?: unknown; ends?: unknown };
    geometry?: { rings?: Ring[] };
}

// The service sends a blank for a time it doesn't have.
function readTime(value: unknown) {
    return typeof value === 'string' && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(value) ? value : undefined;
}

export function readHazards(response: unknown): Hazard[] {
    const features = (response as { features?: HazardFeature[] } | null)?.features;
    if (!Array.isArray(features)) {
        return [];
    }

    return features.flatMap(({ attributes, geometry }) => {
        const name = attributes?.prod_type;
        const rings = geometry?.rings;
        if (typeof name !== 'string' || !name || !Array.isArray(rings) || rings.length === 0) {
            return [];
        }

        const area = { west: Infinity, south: Infinity, east: -Infinity, north: -Infinity };
        for (const [lon, lat] of rings.flat()) {
            area.west = Math.min(area.west, lon);
            area.east = Math.max(area.east, lon);
            area.south = Math.min(area.south, lat);
            area.north = Math.max(area.north, lat);
        }

        return [{ name, starts: readTime(attributes?.onset), ends: readTime(attributes?.ends), rings, area }];
    });
}

export interface Hazards {
    hazards: Hazard[];
    // False when the area held more than one answer can.
    complete: boolean;
}

export async function fetchHazards(area: Area, zoom: number, signal: AbortSignal): Promise<Hazards> {
    const response = await fetch(hazardQueryUrl(area, zoom), { signal });
    if (!response.ok) {
        throw new Error('The warnings could not be loaded.');
    }

    // ArcGIS reports errors as 200 with an error object, which must never look like no warnings.
    const json = await response.json() as { features?: unknown; exceededTransferLimit?: unknown } | null;
    if (!Array.isArray(json?.features)) {
        throw new Error('The warnings could not be loaded.');
    }

    return { hazards: readHazards(json), complete: json.exceededTransferLimit !== true };
}

// Whether a point is inside, counting how many edges lie to its east. Holes are rings too, so they come out as outside.
function contains(hazard: Hazard, lat: number, lon: number) {
    const { west, south, east, north } = hazard.area;
    if (lon < west || lon > east || lat < south || lat > north) {
        return false;
    }

    let inside = false;
    for (const ring of hazard.rings) {
        for (let index = 0, before = ring.length - 1; index < ring.length; before = index++) {
            const [x1, y1] = ring[index];
            const [x2, y2] = ring[before];
            if (y1 > lat !== y2 > lat && lon < (x2 - x1) * (lat - y1) / (y2 - y1) + x1) {
                inside = !inside;
            }
        }
    }

    return inside;
}

// Whether any of an area shows: part of its outline is in view, or the view is inside it.
function overlaps(hazard: Hazard, view: Area) {
    const { west, south, east, north } = hazard.area;
    if (east < view.west || west > view.east || north < view.south || south > view.north) {
        return false;
    }

    return contains(hazard, (view.south + view.north) / 2, (view.west + view.east) / 2)
        || hazard.rings.some(ring => ring.some(([lon, lat]) =>
            lon >= view.west && lon <= view.east && lat >= view.south && lat <= view.north));
}

/** The kinds shown in a view, most urgent first, for the key. */
export function hazardsInView(hazards: Hazard[], view: Area) {
    return [...new Set(hazards.filter(hazard => overlaps(hazard, view)).map(hazard => hazard.name))].sort(byUrgency);
}

export interface HazardLine {
    name: string;
    colour: string;
    // Such as "until Fri, 12/25, 7:00 AM". Missing when no end was given and it has already started.
    when?: string;
}

function describeWhen(hazard: Hazard, now: number) {
    const starts = hazard.starts && Date.parse(hazard.starts) > now ? `from ${alertTime(hazard.starts)}` : '';
    const ends = hazard.ends ? `until ${alertTime(hazard.ends)}` : '';
    return [starts, ends].filter(Boolean).join(' ') || undefined;
}

/** What covers a point, most urgent first. Neighbouring areas can repeat one alert, which is listed once. */
export function hazardsAt(hazards: Hazard[], lat: number, lon: number, now: number): HazardLine[] {
    const lines = new Map<string, HazardLine>();
    for (const hazard of hazards) {
        if (contains(hazard, lat, lon)) {
            const when = describeWhen(hazard, now);
            lines.set(`${hazard.name}|${when}`, { name: hazard.name, colour: hazardColour(hazard.name), ...(when ? { when } : {}) });
        }
    }

    return [...lines.values()].sort((a, b) => byUrgency(a.name, b.name));
}
