import assert from 'node:assert/strict';
import { test } from 'node:test';
import { windBands, type WindReport } from '../src/api/windReports.ts';
import { shadeWind, standsAbove, windShadeColour, windShadeGradient, windShadeStops, type WindShade } from '../src/api/windShade.ts';

const area = { west: -72, south: 42, east: -66, north: 47 };

function report(lat: number, lon: number, mph: number): WindReport {
    return { station: `${lat},${lon}`, lat, lon, time: 0, mph };
}

function mercator(lat: number) {
    return Math.asinh(Math.tan(lat * Math.PI / 180));
}

function at(shade: WindShade, lat: number, lon: number) {
    const { west, east, north, south } = shade.area;
    const column = Math.floor((lon - west) / (east - west) * shade.width);
    const row = Math.floor((mercator(north) - mercator(lat)) / (mercator(north) - mercator(south)) * shade.height);
    const cell = row * shade.width + column;
    return { mph: shade.mph[cell], solidity: shade.solidity[cell] };
}

test('the shading matches a band at its middle and blends between bands', () => {
    assert.deepEqual(windShadeColour(0), windShadeStops[0].rgb);
    assert.deepEqual(windShadeColour(15), windShadeStops[1].rgb);
    assert.deepEqual(windShadeColour(90), windShadeStops[4].rgb);
    assert.deepEqual(windShadeColour(10), [52, 170, 173]);
    assert.equal(windShadeStops.length, windBands.length);
    windShadeStops.forEach((stop, index) => {
        assert.ok(stop.mph >= windBands[index].from && stop.mph < (windBands[index + 1]?.from ?? Infinity));
    });
    assert.match(windShadeGradient(), /^linear-gradient\(to right, rgb\(64 140 255\) 10%, .*rgb\(225 25 35\) 90%\)$/);
});

test('each station colours its own surroundings, with a blend between them', () => {
    const shade = shadeWind([report(44, -70, 10), report(44, -69, 30)], area, 7);

    assert.ok(Math.abs(at(shade, 44, -70).mph - 10) < 2);
    assert.ok(Math.abs(at(shade, 44, -69).mph - 30) < 2);
    assert.ok(Math.abs(at(shade, 44, -69.5).mph - 20) < 2);
    assert.equal(at(shade, 44, -70).solidity, 1);
});

test('places far from every station are left clear', () => {
    const shade = shadeWind([report(44, -71, 20)], area, 7);

    assert.equal(at(shade, 44, -66.2).solidity, 0);
    const edge = at(shade, 44, -69.4).solidity;
    assert.ok(edge > 0 && edge < 1);
    assert.ok(shadeWind([], area, 7).solidity.every(value => value === 0));
});

test('zoomed out, a lone station still colours only its own region', () => {
    const ocean = { west: -90, south: 20, east: -40, north: 50 };
    for (const zoom of [4, 5, 6]) {
        const shade = shadeWind([report(32, -64, 20)], ocean, zoom);
        assert.equal(at(shade, 32, -64).solidity, 1);
        assert.equal(at(shade, 32, -58).solidity, 0);
        assert.equal(at(shade, 37, -64).solidity, 0);
    }
});

test('a mountain top is left clear and does not colour the valleys around it, but a windy area is shaded', () => {
    const valleys = [report(44, -71.3, 10), report(44.5, -71.3, 12), report(44.2, -70.8, 8)];
    const mountain = shadeWind([...valleys, report(44.27, -71.3, 74)], area, 7);
    assert.equal(at(mountain, 44.27, -71.3).solidity, 0);
    for (const valley of valleys) {
        const { mph, solidity } = at(mountain, valley.lat, valley.lon);
        assert.ok(Math.abs(mph - valley.mph) < 2, `${valley.station} is shaded ${mph}`);
        assert.ok(solidity > 0.9, `${valley.station} is ${solidity} solid`);
    }

    const storm = shadeWind([report(44, -71.3, 60), report(44.5, -71.3, 65), report(44.27, -71.3, 74)], area, 7);
    assert.ok(at(storm, 44.27, -71.3).mph > 60);
    assert.equal(at(storm, 44.27, -71.3).solidity, 1);

    const alone = shadeWind([report(44.27, -71.3, 74)], area, 7);
    assert.ok(Math.abs(at(alone, 44.27, -71.3).mph - 74) < 0.01);
    assert.equal(standsAbove(24, 5), false);
});

test('strong wind among calmer stations is never shaded as calm, at any zoom', () => {
    const coast = [report(44.5, -68.5, 17), report(44, -69.5, 19), report(43.6, -70.2, 18)];
    for (const zoom of [4, 5, 6, 7, 10]) {
        for (const mph of [30, 42, 50, 74]) {
            const { mph: shaded, solidity } = at(shadeWind([...coast, report(43.8, -68.8, mph)], area, zoom), 43.8, -68.8);
            assert.ok(solidity === 0 || shaded > mph * 0.6, `${mph} mph is shaded ${shaded} at zoom ${zoom}`);
        }
    }
});

test('the grid covers the area and keeps its size on the ground when zoomed in past full detail', () => {
    const shade = shadeWind([report(44, -70, 10)], area, 7);
    const closer = shadeWind([report(44, -70, 10)], area, 10);

    assert.ok(Math.abs(shade.area.west - area.west) < 1e-6 && Math.abs(shade.area.north - area.north) < 1e-6);
    assert.ok(shade.area.east >= area.east && shade.area.south <= area.south);
    assert.deepEqual([closer.width, closer.height], [shade.width, shade.height]);
    assert.ok(shadeWind([], area, 5).width < shade.width);
});
