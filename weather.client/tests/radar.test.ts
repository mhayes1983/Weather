import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
    arcgisImageTileUrl, arcgisTileUrl, mapModes, precipTypeKey, readLayerTimes, readSwatches, readTemperatureLegend, tropicalLayers,
} from '../src/api/radar.ts';

const capabilities = `<?xml version="1.0"?>
<WMS_Capabilities version="1.3.0">
  <Capability>
    <Layer>
      <Name>WMS</Name>
      <Dimension name="time" units="ISO8601">2020-01-01T00:00:00.000Z</Dimension>
      <Layer queryable="1">
        <Name>other_layer</Name>
        <Dimension name="time" units="ISO8601">2026-11-06T10:00:00.000Z,2026-11-06T10:05:00.000Z</Dimension>
      </Layer>
      <Layer queryable="1">
        <Name>goes_longwave_imagery</Name>
        <Dimension name="time" default="2026-11-06T13:03:00Z" units="ISO8601" nearestValue="1">2026-11-06T12:53:00.000Z, 2026-11-06T12:58:00.000Z,2026-11-06T13:03:00.000Z</Dimension>
      </Layer>
      <Layer>
        <Name>no_times</Name>
      </Layer>
    </Layer>
  </Capability>
</WMS_Capabilities>`;

test('reads the times of the named layer, not the first in the document', () => {
    assert.deepEqual(readLayerTimes(capabilities, 'goes_longwave_imagery'), [
        '2026-11-06T12:53:00.000Z',
        '2026-11-06T12:58:00.000Z',
        '2026-11-06T13:03:00.000Z',
    ]);
});

test('returns no times for a missing layer or one without times', () => {
    assert.deepEqual(readLayerTimes(capabilities, 'missing'), []);
    assert.deepEqual(readLayerTimes(capabilities, 'no_times'), []);
});

test('builds the Web Mercator bounds of a tile', () => {
    const url = new URL(arcgisTileUrl('https://example.test/MapServer', '0', 0, 0, 1, 7));
    const edge = 20037508.34;

    assert.equal(url.pathname, '/MapServer/export');
    assert.deepEqual(url.searchParams.get('bbox')!.split(',').map(Number), [-edge, 0, 0, edge]);
    assert.equal(url.searchParams.get('bboxSR'), '3857');
    assert.equal(url.searchParams.get('imageSR'), '3857');
    assert.equal(url.searchParams.get('layers'), 'show:0');
    assert.equal(url.searchParams.get('size'), '256,256');
    assert.equal(url.searchParams.get('v'), '7');
});

test('a tile over Maine stays inside its zoom level grid', () => {
    const url = new URL(arcgisTileUrl('https://example.test/MapServer', '0', 19, 23, 6, 0));
    const [xmin, ymin, xmax, ymax] = url.searchParams.get('bbox')!.split(',').map(Number);

    assert.ok(xmin < -7_800_000 && xmax > -7_800_000, 'tile covers about 70°W');
    assert.ok(ymin < 5_621_000 && ymax > 5_621_000, 'tile covers about 45°N');
    assert.ok(Math.abs(xmax - xmin - (ymax - ymin)) < 0.1, 'tile is square');
});

test('reads the temperature scale in range, keyed by the top of each band', () => {
    const legend = {
        layers: [
            { layerId: 4, legend: [{ label: '0 - 1', imageData: 'WRONG', contentType: 'image/png' }] },
            {
                layerId: 8,
                legend: [
                    { label: '-80.139999 - -30', imageData: 'A', contentType: 'image/png' },
                    { label: '-20.99999999 - -20', imageData: 'B', contentType: 'image/png' },
                    { label: '-19.99999999 - -19', imageData: 'C', contentType: 'image/png' },
                    { label: '31.00000001 - 32', imageData: 'D', contentType: 'image/png' },
                    { label: '109.0000001 - 110', imageData: 'E', contentType: 'image/png' },
                    { label: '110.0000001 - 140', imageData: 'F', contentType: 'image/png' },
                ],
            },
        ],
    };

    assert.deepEqual(readTemperatureLegend(legend), [
        { fahrenheit: -19, image: 'data:image/png;base64,C' },
        { fahrenheit: 32, image: 'data:image/png;base64,D' },
        { fahrenheit: 110, image: 'data:image/png;base64,E' },
    ]);
});

test('reads no temperature scale from an unexpected response', () => {
    assert.deepEqual(readTemperatureLegend({}), []);
});

test('keys the precip type legend blocks in NOAA order', () => {
    // NOAA's image has seven equal blocks labelled with these codes. If the image
    // changes, the hover zones would name the wrong colours.
    assert.deepEqual(precipTypeKey.map(entry => entry.code), ['WS', 'S', 'C', 'H', 'CS', 'ST', 'CT']);
    assert.ok(precipTypeKey.every(entry => entry.label && entry.description));
});

test('gives every mode a unique id and one kind of legend', () => {
    assert.equal(new Set(mapModes.map(mode => mode.id)).size, mapModes.length);

    for (const mode of mapModes) {
        const legends = [Boolean(mode.legend), Boolean(mode.legendKey), Boolean(mode.scale), Boolean(mode.swatches)].filter(Boolean);
        assert.ok(legends.length <= 1, `${mode.id} has ${legends.length} legends`);
    }
});

test('explains the clouds scale and links the warning colours', () => {
    const clouds = mapModes.find(mode => mode.id === 'clouds')!;
    const lightning = mapModes.find(mode => mode.id === 'lightning')!;

    assert.ok(clouds.scale && clouds.scale.colours.length >= 2);
    assert.match(clouds.scale.start, /warmer/i);
    assert.match(clouds.scale.end, /colder/i);
    assert.ok(lightning.overlay);
    assert.match(lightning.noteLink?.href ?? '', /^https:\/\/www\.weather\.gov\//);
});

test('animates the observed scans, and every other mode says what it shows', () => {
    const still = mapModes.filter(mode => !mode.animated);

    assert.deepEqual(mapModes.filter(mode => mode.animated).map(mode => mode.id), ['radar', 'precipType', 'clouds', 'lightning']);
    for (const mode of still) {
        assert.ok(mode.latestLabel, `${mode.id} has no heading label`);
    }
});

test('draws wind from station reports with its own key', () => {
    const wind = mapModes.find(mode => mode.id === 'wind')!;

    assert.equal(wind.kind, 'stations');
    assert.equal(wind.legend, 'wind');
    assert.match(wind.service, /\/obs\/surface_obs\/MapServer$/);
    assert.match(wind.note, /measured/i);
});

test('gives only temperature the temperature scale', () => {
    assert.deepEqual(mapModes.filter(mode => mode.legend === 'temperature').map(mode => mode.id), ['temperature']);
});

test('groups every mode as now or an outlook, and offers hurricanes only while active', () => {
    assert.deepEqual(mapModes.filter(mode => mode.group === 'outlook').map(mode => mode.id), ['rainfall', 'winter', 'severe', 'tropical', 'smoke']);
    assert.deepEqual(mapModes.filter(mode => mode.onlyWhenActive).map(mode => mode.id), ['tropical']);
    for (const mode of mapModes.filter(candidate => candidate.kind.startsWith('arcgis') && candidate.id !== 'temperature')) {
        assert.ok(mode.swatches, `${mode.id} has no key`);
    }
});

test('finds each NHC storm slot\'s cone, track, points and warnings', () => {
    const { cones, drawn } = tropicalLayers();

    assert.equal(cones.length, 15);
    assert.deepEqual([cones[0], cones[5], cones.at(-1)], [8, 138, 372]);
    assert.deepEqual(drawn.slice(0, 4), [9, 8, 7, 6]);
    assert.ok(drawn.includes(373));
});

test('asks an image service for the hour its version starts, with its rendering', () => {
    const smoke = mapModes.find(mode => mode.id === 'smoke')!;
    const hour = Date.UTC(2026, 11, 12, 15);
    const url = new URL(arcgisImageTileUrl(smoke, 4, 5, 4, hour / smoke.refreshMs));

    assert.match(url.pathname, /\/ImageServer\/exportImage$/);
    assert.equal(url.searchParams.get('time'), String(hour));
    assert.equal(JSON.parse(url.searchParams.get('renderingRule')!).rasterFunction, 'smoke_don_0921');
    assert.equal(url.searchParams.get('bbox'), new URL(arcgisTileUrl(smoke.service, '', 4, 5, 4, 0)).searchParams.get('bbox'));
});

test('keys every class the rainfall and snow depth maps draw', () => {
    // The live legends' labels on 2026-12-12, highest first for rainfall.
    const live: Record<string, string[]> = {
        rainfall: ['20.00 (inches)', '15.00', '10.00', '7.00', '5.00', '4.00', '3.00', '2.50', '2.00', '1.75', '1.50', '1.25', '1.00', '0.75', '0.50', '0.25', '0.10', '0.01', '0'],
        snowDepth: ['0 - 0.39', '0.39 - 2.0', '2.0 - 3.9', '3.9 - 9.8', '9.8 - 20', '20 - 39', '39 - 59', '59 - 98', '98 - 197', '197 - 295', '295 - 394', '394 - 787'],
    };

    for (const [id, labels] of Object.entries(live)) {
        const mode = mapModes.find(candidate => candidate.id === id)!;
        const legend = { layers: [{ layerId: mode.swatches!.layer, legend: labels.map(label => ({ label, imageData: label, contentType: 'image/png' })) }] };
        const shown = new Set(readSwatches(legend, mode.swatches!).map(swatch => swatch.image));
        const drawn = labels.filter(label => label !== '0');

        assert.equal(mode.swatches!.pick!.length, drawn.length, id);
        for (const label of drawn) {
            assert.ok(shown.has(`data:image/png;base64,${label}`), `${id} has no key for ${label}`);
        }
    }
});

test('picks and renames legend swatches, or shows them all if none match', () => {
    const legend = {
        layers: [{
            layerId: 9,
            legend: ['20.00 (inches)', '1.00', '0.10', '0'].map(label => ({ label, imageData: 'AA', contentType: 'image/png' })),
        }],
    };

    assert.deepEqual(
        readSwatches(legend, { layer: 9, caption: '', pick: [['0.10', '0.1'], ['1.00', '1'], ['20.00', '20+']] }).map(swatch => swatch.label),
        ['0.1', '1', '20+']);
    assert.equal(readSwatches(legend, { layer: 9, caption: '', pick: [['renamed', 'x']] }).length, 4);
    assert.deepEqual(readSwatches(legend, { layer: 1, caption: '' }), []);
    assert.equal(readSwatches(legend, { layer: 9, caption: '' })[1].image, 'data:image/png;base64,AA');
});
