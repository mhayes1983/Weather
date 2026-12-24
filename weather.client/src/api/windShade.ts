import type { Area, WindReport } from './windReports.ts';

// The wind map's colour between stations. NOAA has no shaded wind layer a browser can load, so it's worked out here
// from the same reports as the arrows: an estimate, which the page says.

// The middle of each wind band, in a brighter version of its colour, so the shading matches the arrows without hiding
// them and stands out from the map's own green and blue. Fixed, because the map is light in both themes.
export const windShadeStops: { mph: number; rgb: [number, number, number] }[] = [
    { mph: 5, rgb: [64, 140, 255] },
    { mph: 15, rgb: [40, 200, 90] },
    { mph: 25, rgb: [255, 214, 10] },
    { mph: 35, rgb: [255, 120, 20] },
    { mph: 45, rgb: [225, 25, 35] },
];

export const windShadeMaxMph = 50;

export function windShadeColour(mph: number): [number, number, number] {
    const next = windShadeStops.findIndex(stop => mph < stop.mph);
    if (next === 0) {
        return windShadeStops[0].rgb;
    }

    if (next === -1) {
        return windShadeStops[windShadeStops.length - 1].rgb;
    }

    const from = windShadeStops[next - 1];
    const to = windShadeStops[next];
    const share = (mph - from.mph) / (to.mph - from.mph);
    return from.rgb.map((value, index) => Math.round(value + (to.rgb[index] - value) * share)) as [number, number, number];
}

// The legend's bar, from 0 to `windShadeMaxMph`.
export function windShadeGradient() {
    const stops = windShadeStops.map(({ mph, rgb }) => `rgb(${rgb.join(' ')}) ${mph / windShadeMaxMph * 100}%`);
    return `linear-gradient(to right, ${stops.join(', ')})`;
}

const tileSize = 256;
const maxLatitude = 85;

// NOAA thins the stations by zoom up to here, so they stay about as far apart on screen. Past it every station
// shows and they spread out, so the grid keeps this zoom's size on the ground.
const fullDetailZoom = 7;

// In pixels at the grid's zoom: the size of a cell, how far a station's wind reaches, where that starts to fade, and
// a distance added to each station's so none of them stands out as a dot.
const cellPixels = 6;
const fullReachPixels = 170;
const fullFadePixels = 100;
const fullSoftenPixels = 25;

// Around a station left out of the shading, how far it's fully clear and where the shading is back to normal. Both are
// at least a cell or two, so the clearing is never lost between cells.
const fullClearPixels = 10;
const fullClearedPixels = 28;

// Zoomed out past here, those distances shrink with the map, so a station never colours more than about 200 miles.
const widestReachZoom = 6;

function toPixel(lat: number, lon: number, zoom: number) {
    const scale = tileSize * 2 ** zoom;
    const sine = Math.sin(Math.min(maxLatitude, Math.max(-maxLatitude, lat)) * Math.PI / 180);
    return {
        x: (lon + 180) / 360 * scale,
        y: (0.5 - Math.log((1 + sine) / (1 - sine)) / (4 * Math.PI)) * scale,
    };
}

function toLatLon(x: number, y: number, zoom: number) {
    const scale = tileSize * 2 ** zoom;
    return {
        lat: Math.atan(Math.sinh(Math.PI * (1 - 2 * y / scale))) * 180 / Math.PI,
        lon: x / scale * 360 - 180,
    };
}

export interface WindShade {
    width: number;
    height: number;
    // The grid's own edges, a little outside the area asked for because cells are whole.
    area: Area;
    // Each cell's estimated wind in mph, by row from the north, and how solid it is: 1 near stations, falling to 0
    // where none is near enough to say.
    mph: Float32Array;
    solidity: Float32Array;
}

// Whether a reading is far above what the stations around it suggest, as a mountain top's is. Its arrow still shows,
// but shading its valleys the same would mislead, and shading its own spot like the valleys would hide the wind there,
// so the map is left clear around it.
export function standsAbove(mph: number, around: number) {
    return mph > around * 2 && mph > around + 25;
}

/** Averages nearby stations for each cell of a grid over the area, weighted towards the nearest. */
export function shadeWind(reports: WindReport[], area: Area, zoom: number): WindShade {
    const gridZoom = Math.min(zoom, fullDetailZoom);
    const shrink = Math.min(1, 2 ** (gridZoom - widestReachZoom));
    const reachPixels = fullReachPixels * shrink;
    const fadePixels = fullFadePixels * shrink;
    const softenPixels = fullSoftenPixels * shrink;
    const clearPixels = Math.max(fullClearPixels * shrink, cellPixels);
    const clearedPixels = Math.max(fullClearedPixels * shrink, 2 * cellPixels);
    const topLeft = toPixel(area.north, area.west, gridZoom);
    const bottomRight = toPixel(area.south, area.east, gridZoom);
    const width = Math.max(1, Math.ceil((bottomRight.x - topLeft.x) / cellPixels));
    const height = Math.max(1, Math.ceil((bottomRight.y - topLeft.y) / cellPixels));

    const total = new Float32Array(width * height);
    const weights = new Float32Array(width * height);
    const nearest = new Float32Array(width * height).fill(Infinity);
    const stations = reports.map(report => {
        const { x, y } = toPixel(report.lat, report.lon, gridZoom);
        return { x: x - topLeft.x, y: y - topLeft.y, mph: report.mph };
    });

    // Falls to 0 at the reach, so a station never ends in a visible edge.
    function weightAt(distance: number) {
        return distance >= reachPixels ? 0 : ((reachPixels - distance) / (reachPixels * (distance + softenPixels))) ** 2;
    }

    // Visits only the cells within a radius of the station, so thousands of stations stay quick.
    function eachCellNear(station: { x: number; y: number }, radius: number, visit: (cell: number, distance: number) => void) {
        const cells = (position: number, count: number) => [
            Math.max(0, Math.floor((position - radius) / cellPixels)),
            Math.min(count - 1, Math.ceil((position + radius) / cellPixels)),
        ];
        const [left, right] = cells(station.x, width);
        const [top, bottom] = cells(station.y, height);
        for (let row = top; row <= bottom; row++) {
            for (let column = left; column <= right; column++) {
                const distance = Math.hypot((column + 0.5) * cellPixels - station.x, (row + 0.5) * cellPixels - station.y);
                if (distance < radius) {
                    visit(row * width + column, distance);
                }
            }
        }
    }

    function add(station: { x: number; y: number; mph: number }) {
        eachCellNear(station, reachPixels, (cell, distance) => {
            const weight = weightAt(distance);
            total[cell] += weight * station.mph;
            weights[cell] += weight;
            nearest[cell] = Math.min(nearest[cell], distance);
        });
    }

    // What the other stations say a station's own wind should be. Only fast ones are asked, which are few.
    function around(station: { x: number; y: number; mph: number }) {
        let sum = 0;
        let weight = 0;
        for (const other of stations) {
            if (other !== station) {
                const share = weightAt(Math.hypot(other.x - station.x, other.y - station.y));
                sum += share * other.mph;
                weight += share;
            }
        }

        return weight > 0 ? sum / weight : undefined;
    }

    const leftOut: typeof stations = [];
    for (const station of stations) {
        const expected = station.mph > 25 ? around(station) : undefined;
        if (expected === undefined || !standsAbove(station.mph, expected)) {
            add(station);
        } else {
            leftOut.push(station);
        }
    }

    const mph = new Float32Array(width * height);
    const solidity = new Float32Array(width * height);
    for (let cell = 0; cell < mph.length; cell++) {
        if (weights[cell] > 0) {
            mph[cell] = total[cell] / weights[cell];
            solidity[cell] = Math.min(1, (reachPixels - nearest[cell]) / (reachPixels - fadePixels));
        }
    }

    for (const station of leftOut) {
        eachCellNear(station, clearedPixels, (cell, distance) => {
            const share = Math.max(0, (distance - clearPixels) / (clearedPixels - clearPixels));
            solidity[cell] = Math.min(solidity[cell], share);
        });
    }

    const northWest = toLatLon(topLeft.x, topLeft.y, gridZoom);
    const southEast = toLatLon(topLeft.x + width * cellPixels, topLeft.y + height * cellPixels, gridZoom);
    return { width, height, area: { west: northWest.lon, north: northWest.lat, east: southEast.lon, south: southEast.lat }, mph, solidity };
}
