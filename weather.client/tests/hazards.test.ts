import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
    fetchHazards, hazardColour, hazardQueryUrl, hazardsAt, hazardsInView, readHazards, type Hazard,
} from '../src/api/hazards.ts';

const now = Date.parse('2026-12-24T16:00:00-05:00');

function square(west: number, south: number, east: number, north: number): [number, number][] {
    return [[west, south], [west, north], [east, north], [east, south], [west, south]];
}

function feature(name: string, rings: [number, number][][], onset = ' ', ends = ' ') {
    return { attributes: { prod_type: name, onset, ends }, geometry: { rings } };
}

async function answering<T>(body: unknown, status: number, run: () => Promise<T>) {
    const original = globalThis.fetch;
    globalThis.fetch = (async () => new Response(JSON.stringify(body), { status })) as typeof fetch;
    try {
        return await run();
    } finally {
        globalThis.fetch = original;
    }
}

const hazards: Hazard[] = readHazards({
    features: [
        feature('Flood Watch', [square(-71, 43, -69, 45)], '2026-12-24T14:40:00-05:00', '2026-12-25T19:00:00-05:00'),
        feature('High Wind Warning', [square(-70.5, 43.5, -69.5, 44.5)], '2026-12-24T14:40:00-05:00', '2026-12-25T07:00:00-05:00'),
        // The same alert again, for the zone next door.
        feature('High Wind Warning', [square(-70.2, 43.5, -69, 44.5)], '2026-12-24T14:40:00-05:00', '2026-12-25T07:00:00-05:00'),
        feature('Coastal Flood Advisory', [square(-70.1, 43.6, -69.9, 43.9)], '2026-12-25T09:00:00-05:00', '2026-12-25T13:00:00-05:00'),
        feature('Flood Warning', [square(-68, 46, -67, 47), square(-67.7, 46.3, -67.3, 46.7)], '2026-12-24T15:47:00-05:00'),
    ],
});

test('lists what covers a point once each, most urgent first, with its times as issued', () => {
    assert.deepEqual(hazardsAt(hazards, 43.8, -70, now), [
        { name: 'High Wind Warning', colour: '#daa520', when: 'until Fri, 12/25, 7:00 AM' },
        { name: 'Coastal Flood Advisory', colour: '#7cfc00', when: 'from Fri, 12/25, 9:00 AM until Fri, 12/25, 1:00 PM' },
        { name: 'Flood Watch', colour: '#2e8b57', when: 'until Fri, 12/25, 7:00 PM' },
    ]);
    assert.deepEqual(hazardsAt(hazards, 40, -70, now), []);
});

test('leaves out holes, and an alert with no end says nothing about one', () => {
    assert.deepEqual(hazardsAt(hazards, 46.1, -67.9, now), [{ name: 'Flood Warning', colour: '#00ff00' }]);
    assert.deepEqual(hazardsAt(hazards, 46.5, -67.5, now), []);
});

test('the key lists only the kinds in view, even when the view is inside one area', () => {
    assert.deepEqual(hazardsInView(hazards, { west: -72, south: 42, east: -66, north: 48 }),
        ['High Wind Warning', 'Flood Warning', 'Coastal Flood Advisory', 'Flood Watch']);
    assert.deepEqual(hazardsInView(hazards, { west: -70.9, south: 43.1, east: -70.8, north: 43.2 }), ['Flood Watch']);
    assert.deepEqual(hazardsInView(hazards, { west: -60, south: 42, east: -58, north: 44 }), []);
});

test('a kind the list does not know still shows, last and in grey', () => {
    const added = [...hazards, ...readHazards({ features: [feature('New Kind of Alert', [square(-71, 43, -69, 45)])] })];

    assert.equal(hazardsAt(added, 43.8, -70, now).at(-1)?.name, 'New Kind of Alert');
    assert.equal(hazardColour('New Kind of Alert'), '#808080');
});

test('skips entries with no name or outline', () => {
    assert.deepEqual(readHazards({ features: [{ attributes: { prod_type: 'Flood Watch' } }, { geometry: { rings: [square(0, 0, 1, 1)] } }] }), []);
    assert.deepEqual(readHazards(null), []);
});

test('asks for the area around the view, with outlines as fine as the zoom shows', () => {
    const area = { west: -190, south: 40, east: -60, north: 50 };
    const near = new URL(hazardQueryUrl(area, 7)).searchParams;
    const far = new URL(hazardQueryUrl(area, 4)).searchParams;

    assert.equal(near.get('geometry'), '-180.000,40.000,-60.000,50.000');
    assert.ok(Number(near.get('maxAllowableOffset')) < Number(far.get('maxAllowableOffset')));
});

test('a failure never looks like no warnings', async () => {
    const area = { west: -71, south: 43, east: -69, north: 45 };
    const load = () => fetchHazards(area, 7, new AbortController().signal);

    await assert.rejects(answering({ error: { code: 500 } }, 200, load));
    await assert.rejects(answering({}, 503, load));
    assert.deepEqual(await answering({ features: [] }, 200, load), { hazards: [], complete: true });
    assert.equal((await answering({ features: [], exceededTransferLimit: true }, 200, load)).complete, false);
});
