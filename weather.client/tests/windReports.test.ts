import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
    compassPoint, describeWind, readWindReports, windBand, windBands, windLayerForZoom, windQueryUrl,
} from '../src/api/windReports.ts';

const response = {
    features: [
        {
            attributes: { stationname: 'KRKD', timeobs: 1796561760000, windspeed: 12.05, winddir: 30, windgust: 19.05 },
            geometry: { x: -69.09, y: 44.07 },
        },
        {
            attributes: { stationname: 'KLCI', timeobs: 1796561760000, windspeed: 0, winddir: 0, windgust: null },
            geometry: { x: -71.43, y: 43.57 },
        },
        {
            attributes: { stationname: 'KDAW', timeobs: 1796561460000, windspeed: null, winddir: null, windgust: null },
            geometry: { x: -70.93, y: 43.28 },
        },
        {
            attributes: { stationname: 'KNOGEO', windspeed: 5 },
        },
    ],
};

test('reads reports in mph and drops stations without wind or a place', () => {
    const reports = readWindReports(response);

    assert.deepEqual(reports.map(report => report.station), ['KRKD', 'KLCI']);
    assert.equal(Math.round(reports[0].mph), 14);
    assert.equal(Math.round(reports[0].gustMph!), 22);
    assert.equal(reports[0].direction, 30);
    assert.equal(reports[0].lat, 44.07);
    assert.equal(reports[0].lon, -69.09);
});

test('a calm report has no direction or gust', () => {
    const calm = readWindReports(response)[1];

    assert.equal(calm.mph, 0);
    assert.equal(calm.direction, undefined);
    assert.equal(calm.gustMph, undefined);
});

test('reads nothing from an error or unexpected response', () => {
    assert.deepEqual(readWindReports({ error: { code: 400 } }), []);
    assert.deepEqual(readWindReports(null), []);
    assert.deepEqual(readWindReports({ features: 'no' }), []);
});

test('bands sustained wind at the NWS advisory and warning speeds', () => {
    assert.equal(windBand(0), windBands[0]);
    assert.equal(windBand(9.9).from, 0);
    assert.equal(windBand(30.9).from, 20);
    assert.equal(windBand(31).from, 31);
    assert.equal(windBand(40).from, 40);
    assert.equal(windBand(90).from, 40);
});

test('shows more stations as the map zooms in', () => {
    assert.equal(windLayerForZoom(4), 230);
    assert.equal(windLayerForZoom(5), 240);
    assert.equal(windLayerForZoom(6), 250);
    assert.equal(windLayerForZoom(7), 260);
    assert.equal(windLayerForZoom(10), 260);
});

test('asks one sublayer for the stations with wind in an area', () => {
    const url = new URL(windQueryUrl(260, { west: -71.2, south: 42.9, east: -66.8, north: 47.5 }));

    assert.equal(url.host, 'mapservices.weather.noaa.gov');
    assert.equal(url.pathname, '/vector/rest/services/obs/surface_obs/MapServer/260/query');
    assert.equal(url.searchParams.get('where'), 'windspeed IS NOT NULL');
    assert.equal(url.searchParams.get('geometry'), '-71.200,42.900,-66.800,47.500');
    assert.equal(url.searchParams.get('inSR'), '4326');
    assert.equal(url.searchParams.get('outSR'), '4326');
    assert.equal(url.searchParams.get('f'), 'json');
});

test('keeps a padded area on the globe', () => {
    const url = new URL(windQueryUrl(230, { west: -200, south: -95, east: 190, north: 100 }));

    assert.equal(url.searchParams.get('geometry'), '-180.000,-90.000,180.000,90.000');
});

test('names the direction the wind comes from', () => {
    assert.equal(compassPoint(0), 'N');
    assert.equal(compassPoint(30), 'NE');
    assert.equal(compassPoint(350), 'N');
    assert.equal(compassPoint(200), 'S');
});

test('describes a station for its hover text', () => {
    const [gusty, calm] = readWindReports(response);

    assert.match(describeWind(gusty), /^KRKD: NE 14 mph, gusts 22 mph, at /);
    assert.match(describeWind(calm), /^KLCI: calm, at /);
    assert.equal(describeWind({ ...gusty, direction: undefined, gustMph: undefined, time: 0 }), 'KRKD: variable 14 mph');
});
