export type MapModeId =
    | 'radar' | 'precipType' | 'temperature' | 'wind' | 'clouds' | 'lightning' | 'snowDepth'
    | 'rainfall' | 'winter' | 'severe' | 'tropical' | 'smoke';

import { hazardLayer, hazardService } from './hazards.ts';

// An ArcGIS layer drawn under a mode's own.
export interface OverlayLayer {
    service: string;
    layer: string;
    attribution: string;
}

export interface MapMode {
    id: MapModeId;
    label: string;
    // Image tiles from a WMS service, an ArcGIS map service (`export`) or image service
    // (`exportImage`), or station reports the page draws as markers.
    kind: 'wms' | 'arcgis' | 'arcgisImage' | 'stations';
    // Observed or current conditions, or a forecast or outlook; the picker groups them.
    group: 'now' | 'outlook';
    service: string;
    layer: string;
    attribution: string;
    // Animated modes load their scan times and loop; the others show the newest image.
    animated: boolean;
    opacity: number;
    // How often the newest image is checked for.
    refreshMs: number;
    note: string;
    // Shown with the main layer, always at its newest time.
    overlay?: OverlayLayer;
    // What each block of a legend image means, left to right. The image must be
    // divided into this many equal blocks.
    legendKey?: LegendKeyEntry[];
    // A drawn scale in place of the service's legend image, when that image means
    // nothing to a reader.
    scale?: LegendScale;
    // A page that explains colours the legend doesn't cover.
    noteLink?: { href: string; text: string };
    // A legend the page draws itself, for a mode whose service has none it can use.
    legend?: 'temperature' | 'wind' | 'hazards';
    // What a mode that doesn't animate shows, in the page heading.
    latestLabel?: string;
    // Swatches from the ArcGIS service's own legend, for a layer.
    swatches?: SwatchLegend;
    // Offered only while something is there to show, such as an active tropical storm.
    onlyWhenActive?: boolean;
    // A rendering an image service needs, sent as its renderingRule.
    renderingRule?: string;
}

export interface SwatchLegend {
    layer: number;
    caption: string;
    // The service's labels to show, in this order, each with the text shown for it. Without
    // these every entry shows as the service labels it. If none match, every entry shows,
    // so a renamed label never hides the legend.
    pick?: [string, string][];
}

export interface LegendScale {
    // Left to right, as a CSS gradient. These are the image's own colours, so they
    // stay the same in both themes.
    colours: string[];
    start: string;
    end: string;
}

export interface LegendKeyEntry {
    code: string;
    label: string;
    description: string;
}

// NOAA's legend shows only these codes, in this order, as seven equal blocks. They're
// MRMS precipitation flag values 1, 3, 6, 7, 10, 91 and 96. MRMS has no sleet,
// freezing rain or mixed category.
export const precipTypeKey: LegendKeyEntry[] = [
    { code: 'WS', label: 'Warm stratiform rain', description: 'Steady, widespread rain.' },
    { code: 'S', label: 'Snow', description: 'Snow. Sleet and freezing rain have no colour of their own, so they show as snow or rain.' },
    { code: 'C', label: 'Convective rain', description: 'Showers and thunderstorms, often heavy and short-lived.' },
    { code: 'H', label: 'Hail', description: 'Rain mixed with hail, from strong thunderstorms.' },
    { code: 'CS', label: 'Cool stratiform rain', description: 'Steady rain in colder air, often near the rain-snow line.' },
    { code: 'ST', label: 'Tropical stratiform rain', description: 'Steady rain in very moist, tropical air, which can be heavy.' },
    { code: 'CT', label: 'Tropical convective rain', description: 'Downpours in very moist, tropical air, with very high rain rates.' },
];

const noaa = '<a href="https://www.weather.gov/">NOAA/NWS</a>';
const opengeo = 'https://opengeo.ncep.noaa.gov/geoserver';
const nowCoast = 'https://nowcoast.noaa.gov/geoserver';

export const temperatureService = 'https://mapservices.weather.noaa.gov/raster/rest/services/NDFD/NDFD_temp/MapServer';

// The group of 3-hourly temperature images. ArcGIS draws only the group's earliest
// image that's still valid, which is the forecast for now or the next few hours.
// Its sublayers can't be shown on their own: asking for one returns a blank image.
const temperatureGroup = 0;

// Any image sublayer of the group, for its colour scale. They all share one.
const temperatureLegendLayer = 8;

// Observed surface weather. Its wind sublayers (210 to 260) hold station reports,
// queried as data because the service's own barbs show only a few stations until
// zoomed in further than the map goes.
export const windService = 'https://mapservices.weather.noaa.gov/vector/rest/services/obs/surface_obs/MapServer';

const mapServices = 'https://mapservices.weather.noaa.gov';

export const tropicalService = `${mapServices}/tropical/rest/services/tropical/NHC_tropical_weather/MapServer`;

// NHC's service has 15 storm slots (AT1 to AT5, EP1 to EP5, CP1 to CP5), each a group of 26
// layers starting at 4. A slot's forecast points, track, cone and watches and warnings
// are its 2nd to 5th layers, so AT1's cone is 8 and EP1's is 138.
export const tropicalSlots = Array.from({ length: 15 }, (_, slot) => 4 + slot * 26);

export function tropicalLayers(slots = tropicalSlots) {
    return {
        cones: slots.map(group => group + 4),
        drawn: slots.flatMap(group => [group + 5, group + 4, group + 3, group + 2]),
    };
}

export const mapModes: MapMode[] = [
    {
        id: 'radar',
        group: 'now',
        label: 'Radar',
        kind: 'wms',
        service: `${opengeo}/conus/conus_bref_qcd/ows`,
        layer: 'conus_bref_qcd',
        attribution: `Radar: ${noaa}`,
        animated: true,
        opacity: 0.7,
        refreshMs: 120_000,
        note: 'Radar shows precipitation only, and snow can look weaker than it is.',
    },
    {
        id: 'precipType',
        group: 'now',
        label: 'Precip type',
        kind: 'wms',
        service: `${opengeo}/conus/conus_pcpn_typ/ows`,
        layer: 'conus_pcpn_typ',
        attribution: `Precipitation type: ${noaa}`,
        animated: true,
        opacity: 0.75,
        refreshMs: 120_000,
        note: 'Precipitation type is estimated from radar and model temperatures, so it can be wrong near the rain-snow line, and sleet or freezing rain show as snow or rain.',
        legendKey: precipTypeKey,
    },
    {
        id: 'temperature',
        group: 'now',
        label: 'Temperature',
        kind: 'arcgis',
        service: temperatureService,
        layer: String(temperatureGroup),
        attribution: `Temperature: ${noaa}`,
        animated: false,
        opacity: 0.6,
        refreshMs: 1_800_000,
        note: 'Temperature is the National Weather Service forecast for the next few hours, not measured readings.',
        legend: 'temperature',
        latestLabel: 'Latest forecast',
    },
    {
        id: 'wind',
        group: 'now',
        label: 'Wind',
        kind: 'stations',
        service: windService,
        layer: '',
        attribution: `Wind: ${noaa}`,
        animated: false,
        opacity: 1,
        // Most stations report hourly.
        refreshMs: 600_000,
        note: 'Wind is measured at weather stations, not forecast, and fewer stations show when zoomed out. The colour between stations is this site\'s estimate from the ones nearby, and is left clear where none is near. A station much windier than those around it, such as a mountain top, colours only its own arrow, with the map left clear around it. Each arrow points the way the wind is blowing, coloured by its sustained speed and labelled in mph, with any gust after G. A dot with no number is calm. Point at or tap a station for its name and time.',
        legend: 'wind',
        latestLabel: 'Latest reports',
    },
    {
        id: 'clouds',
        group: 'now',
        label: 'Clouds',
        kind: 'wms',
        service: `${nowCoast}/satellite/goes_longwave_imagery/ows`,
        layer: 'goes_longwave_imagery',
        attribution: `Satellite: ${noaa} GOES`,
        animated: true,
        opacity: 0.65,
        refreshMs: 300_000,
        note: 'Clouds are infrared satellite images, so they show day and night. Brighter clouds are colder and higher.',
        // nowCOAST's own legend is a grey ramp labelled only 0 and 255.
        scale: {
            colours: ['#3a3a3a', '#9a9a9a', '#ffffff'],
            start: 'Warmer, lower or clear',
            end: 'Colder, higher clouds',
        },
    },
    {
        id: 'lightning',
        group: 'now',
        label: 'Lightning & warnings',
        kind: 'wms',
        service: `${nowCoast}/lightning_detection/ldn_lightning_strike_density/ows`,
        layer: 'ldn_lightning_strike_density',
        attribution: `Lightning: ${noaa}`,
        animated: true,
        opacity: 0.85,
        refreshMs: 300_000,
        note: 'Lightning is strikes in each 15 minutes, shown by its scale. Shaded areas are current NWS warnings, watches and advisories. Point at or tap one to see what it is and when it ends, in the area\'s own time.',
        noteLink: { href: 'https://www.weather.gov/help-map', text: 'See every warning colour' },
        legend: 'hazards',
        overlay: {
            service: hazardService,
            layer: hazardLayer,
            attribution: `Warnings: ${noaa}`,
        },
    },
    {
        id: 'snowDepth',
        label: 'Snow depth',
        group: 'now',
        kind: 'arcgis',
        service: `${mapServices}/raster/rest/services/snow/NOHRSC_Snow_Analysis/MapServer`,
        // The group draws; its image sublayer alone may not.
        layer: '0',
        attribution: `Snow depth: ${noaa} NOHRSC`,
        animated: false,
        opacity: 0.7,
        refreshMs: 3_600_000,
        note: 'Snow depth is the National Operational Hydrologic Remote Sensing Center\'s analysis of snow on the ground, from station reports, satellites and models, updated about once a day.',
        latestLabel: 'Latest analysis',
        swatches: {
            layer: 3,
            caption: 'Snow on the ground, inches',
            // Every class NOHRSC draws (metric bands shown in inches), so no colour lacks a label.
            pick: [
                ['0 - 0.39', 'Under 0.4'], ['0.39 - 2.0', '0.4–2'], ['2.0 - 3.9', '2–4'], ['3.9 - 9.8', '4–10'],
                ['9.8 - 20', '10–20'], ['20 - 39', '20–39'], ['39 - 59', '39–59'], ['59 - 98', '59–98'],
                ['98 - 197', '98–197'], ['197 - 295', '197–295'], ['295 - 394', '295–394'], ['394 - 787', '394+'],
            ],
        },
    },
    {
        id: 'rainfall',
        label: 'Rain & snow, 3 days',
        group: 'outlook',
        kind: 'arcgis',
        service: `${mapServices}/vector/rest/services/precip/wpc_qpf/MapServer`,
        layer: '9',
        attribution: `Precipitation forecast: ${noaa} WPC`,
        animated: false,
        opacity: 0.6,
        refreshMs: 3_600_000,
        note: 'The Weather Prediction Center\'s forecast of total precipitation over the next 3 days, as water: rain plus melted snow and ice, so a snowstorm shows its water, not its depth.',
        latestLabel: 'Next 3 days',
        swatches: {
            layer: 9,
            caption: 'Total water, inches, at least',
            // Every class WPC draws above zero, lowest first. Each colour starts at its value.
            pick: [
                ['0.01', '0.01'], ['0.10', '0.1'], ['0.25', '0.25'], ['0.50', '0.5'], ['0.75', '0.75'], ['1.00', '1'],
                ['1.25', '1.25'], ['1.50', '1.5'], ['1.75', '1.75'], ['2.00', '2'], ['2.50', '2.5'], ['3.00', '3'],
                ['4.00', '4'], ['5.00', '5'], ['7.00', '7'], ['10.00', '10'], ['15.00', '15'], ['20.00', '20'],
            ],
        },
    },
    {
        id: 'winter',
        label: 'Winter storms',
        group: 'outlook',
        kind: 'arcgis',
        service: `${mapServices}/vector/rest/services/outlooks/wpc_wssi/MapServer`,
        layer: '4',
        attribution: `Winter Storm Severity Index: ${noaa} WPC`,
        animated: false,
        opacity: 0.65,
        refreshMs: 3_600_000,
        note: 'The Winter Storm Severity Index rates how much disruption snow and ice may cause over the next 3 days, from the National Weather Service forecast and what each area is used to, so the same snow can rate higher where it\'s rare. Empty areas expect no winter weather.',
        noteLink: { href: 'https://www.wpc.ncep.noaa.gov/wwd/wssi/wssi.php', text: 'What each level means' },
        latestLabel: 'Next 3 days',
        swatches: { layer: 4, caption: 'Expected impact' },
    },
    {
        id: 'severe',
        label: 'Severe storms',
        group: 'outlook',
        kind: 'arcgis',
        service: `${mapServices}/vector/rest/services/outlooks/SPC_wx_outlks/MapServer`,
        layer: '1',
        attribution: `Convective outlook: ${noaa} SPC`,
        animated: false,
        opacity: 0.6,
        refreshMs: 1_800_000,
        note: 'The Storm Prediction Center\'s outlook for severe thunderstorms today (tornadoes, damaging wind or large hail), from lowest risk to highest. Thunderstorm is general thunder, not severe.',
        noteLink: { href: 'https://www.spc.noaa.gov/misc/about.html#Convective%20Outlooks', text: 'What each risk level means' },
        latestLabel: 'Today\'s outlook',
        swatches: { layer: 1, caption: 'Risk of severe storms' },
    },
    {
        id: 'tropical',
        label: 'Hurricanes',
        group: 'outlook',
        kind: 'arcgis',
        service: tropicalService,
        layer: tropicalLayers().drawn.join(','),
        attribution: `Tropical cyclones: ${noaa} NHC`,
        animated: false,
        opacity: 0.85,
        refreshMs: 1_800_000,
        note: 'The National Hurricane Center\'s forecast for each active tropical storm or hurricane: the cone is where its centre will probably go, and its effects reach well outside it. Coloured coasts are hurricane and tropical storm watches and warnings.',
        noteLink: { href: 'https://www.nhc.noaa.gov/aboutcone.shtml', text: 'How to read the cone' },
        latestLabel: 'Latest advisories',
        swatches: { layer: 9, caption: 'Watches and warnings' },
        onlyWhenActive: true,
    },
    {
        id: 'smoke',
        label: 'Smoke',
        group: 'outlook',
        kind: 'arcgisImage',
        service: `${mapServices}/raster/rest/services/air_quality/ndgd_smoke_sfc_1hr_avg_time/ImageServer`,
        layer: '',
        attribution: `Smoke forecast: ${noaa}`,
        animated: false,
        opacity: 0.7,
        // Hourly forecasts, so each hour asks for its own.
        refreshMs: 3_600_000,
        note: 'Smoke is NOAA\'s air quality model forecast of wildfire smoke near the ground for this hour, not measured. Smoke over 35 µg/m³ is unhealthy for sensitive groups.',
        latestLabel: 'This hour\'s forecast',
        renderingRule: 'smoke_don_0921',
        swatches: {
            layer: 0,
            caption: 'Smoke near the ground, µg/m³',
            pick: [['1', '1'], ['5', '5'], ['12', '12'], ['20', '20'], ['35', '35'], ['55', '55'], ['100', '100'], ['150', '150+']],
        },
    },
];

export function legendUrl(mode: MapMode) {
    return `${mode.service}?service=WMS&version=1.3.0&request=GetLegendGraphic&format=image/png&layer=${mode.layer}`;
}

// The time Dimension of the named layer. A capabilities document can list several
// layers, each with its own times, so the first Dimension in it isn't enough.
export function readLayerTimes(capabilities: string, layer: string): string[] {
    for (const part of capabilities.split('<Layer').slice(1)) {
        const name = /<Name>([^<]*)<\/Name>/.exec(part)?.[1]?.trim();
        if (name !== layer) {
            continue;
        }

        const times = /<Dimension[^>]*name="time"[^>]*>([^<]*)<\/Dimension>/.exec(part)?.[1]?.trim();
        return times ? times.split(',').map(time => time.trim()) : [];
    }

    return [];
}

export async function fetchRadarTimes(mode: MapMode, signal: AbortSignal): Promise<string[]> {
    const response = await fetch(`${mode.service}?service=WMS&version=1.3.0&request=GetCapabilities`, { signal });
    if (!response.ok) {
        throw new Error('The map times could not be loaded.');
    }

    const times = readLayerTimes(await response.text(), mode.layer);
    if (times.length === 0) {
        throw new Error('The map times could not be read.');
    }

    return times;
}

const webMercatorEdge = 20_037_508.342789244;

// An ArcGIS export URL for one 256-pixel Web Mercator tile. `version` changes the URL
// when a newer image should replace one the browser has cached.
export function arcgisTileUrl(service: string, layer: string, x: number, y: number, z: number, version: number) {
    return `${service}/export?bbox=${tileBounds(x, y, z)}&bboxSR=3857&imageSR=3857&size=256,256&format=png32&transparent=true`
        + `&layers=show:${layer}&f=image&v=${version}`;
}

// The same tile from an ArcGIS image service, which holds one image per time. It asks for
// the time its version starts, so each refresh interval shows its own forecast hour.
export function arcgisImageTileUrl(mode: MapMode, x: number, y: number, z: number, version: number) {
    const rule = mode.renderingRule ? `&renderingRule=${encodeURIComponent(JSON.stringify({ rasterFunction: mode.renderingRule }))}` : '';
    return `${mode.service}/exportImage?bbox=${tileBounds(x, y, z)}&bboxSR=3857&imageSR=3857&size=256,256&format=png32`
        + `&time=${version * mode.refreshMs}${rule}&f=image`;
}

function tileBounds(x: number, y: number, z: number) {
    const size = 2 * webMercatorEdge / 2 ** z;
    const xmin = -webMercatorEdge + x * size;
    const ymax = webMercatorEdge - y * size;
    return [xmin, ymax - size, xmin + size, ymax].map(value => value.toFixed(2)).join(',');
}

export interface Swatch {
    label: string;
    image: string;
}

interface ArcgisLegend {
    layers?: { layerId: number; legend?: { label: string; imageData: string; contentType: string }[] }[];
}

export function readSwatches(legend: unknown, swatches: SwatchLegend): Swatch[] {
    const entries = (legend as ArcgisLegend).layers?.find(layer => layer.layerId === swatches.layer)?.legend ?? [];
    const all = entries.map(entry => ({ label: entry.label.trim(), image: `data:${entry.contentType};base64,${entry.imageData}` }));
    if (!swatches.pick) {
        return all;
    }

    const picked = swatches.pick.flatMap(([label, shown]) => {
        const entry = all.find(candidate => candidate.label === label || candidate.label.startsWith(`${label} `));
        return entry ? [{ label: shown, image: entry.image }] : [];
    });
    return picked.length > 0 ? picked : all;
}

export async function fetchSwatches(mode: MapMode, signal: AbortSignal): Promise<Swatch[]> {
    const rule = mode.renderingRule ? `&renderingRule=${encodeURIComponent(JSON.stringify({ rasterFunction: mode.renderingRule }))}` : '';
    const response = await fetch(`${mode.service}/legend?f=json${rule}`, { signal });
    if (!response.ok) {
        throw new Error('The map key could not be loaded.');
    }

    const swatches = readSwatches(await response.json(), mode.swatches!);
    if (swatches.length === 0) {
        throw new Error('The map key could not be read.');
    }

    return swatches;
}

// Whether NHC has a forecast cone anywhere, from one identify call over every slot's cone.
// Errors come back as 200 with an error object, and count as none.
export async function hasActiveTropicalStorm(signal: AbortSignal): Promise<boolean> {
    const area = '-180,0,0,60';
    const response = await fetch(
        `${tropicalService}/identify?geometry=${area}&geometryType=esriGeometryEnvelope&sr=4326`
            + `&layers=all:${tropicalLayers().cones.join(',')}&tolerance=0&mapExtent=${area}&imageDisplay=600,200,96`
            + '&returnGeometry=false&f=json',
        { signal });
    if (!response.ok) {
        return false;
    }

    const body = await response.json() as { results?: unknown[] };
    return (body.results?.length ?? 0) > 0;
}

export interface TemperatureLegendStep {
    // The top of this colour's 1°F band.
    fahrenheit: number;
    image: string;
}

const temperatureLegendRange = { min: -20, max: 110 };

export function readTemperatureLegend(legend: unknown): TemperatureLegendStep[] {
    const layers = (legend as { layers?: { layerId: number; legend?: { label: string; imageData: string; contentType: string }[] }[] }).layers;
    const entries = layers?.find(layer => layer.layerId === temperatureLegendLayer)?.legend ?? [];

    return entries
        .map(entry => ({
            fahrenheit: Math.round(Number(entry.label.split(' - ').at(-1))),
            image: `data:${entry.contentType};base64,${entry.imageData}`,
        }))
        .filter(step => step.fahrenheit > temperatureLegendRange.min && step.fahrenheit <= temperatureLegendRange.max);
}

export async function fetchTemperatureLegend(signal: AbortSignal): Promise<TemperatureLegendStep[]> {
    const response = await fetch(`${temperatureService}/legend?f=json`, { signal });
    if (!response.ok) {
        throw new Error('The temperature scale could not be loaded.');
    }

    const steps = readTemperatureLegend(await response.json());
    if (steps.length === 0) {
        throw new Error('The temperature scale could not be read.');
    }

    return steps;
}
