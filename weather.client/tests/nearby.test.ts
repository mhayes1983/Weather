import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { AuroraReport, NowcastReport, RiverGauge } from '../src/api/nearby.ts';
import { airPeak, auroraText, nowcastText, riverRows } from '../src/nearby.ts';

const nowcast = (change: Partial<NowcastReport>): NowcastReport => ({
    stationName: 'Home', status: 'Ok', message: null, kind: 'None', precipitation: null, intensity: null, at: null, ...change,
});

test('the next hour reads as one line, in the station\'s own time', () => {
    assert.equal(nowcastText(nowcast({ kind: 'Starting', precipitation: 'Rain', intensity: 'Light', at: '2026-10-30T12:15-04:00' })), 'Light rain starting around 12:15 PM');
    assert.equal(nowcastText(nowcast({ kind: 'Stopping', precipitation: 'Snow', intensity: 'Moderate', at: '2026-10-30T13:30-05:00' })), 'Snow easing around 1:30 PM');
    assert.equal(nowcastText(nowcast({ kind: 'Continuing', precipitation: 'Mixed', intensity: 'Heavy' })), 'Heavy rain and snow for at least the next hour');
});

test('nothing expected, or a failure, shows nothing', () => {
    assert.equal(nowcastText(nowcast({})), null);
    assert.equal(nowcastText(nowcast({ status: 'Error', kind: 'Starting', precipitation: 'Rain', at: '2026-10-30T12:15-04:00' })), null);
});

test('the air peak shows only when it\'s worse than now', () => {
    const hours = [
        { time: '2026-10-30T12:00-04:00', aqi: 40, category: 1 },
        { time: '2026-10-30T15:00-04:00', aqi: 72, category: 2 },
    ];
    assert.deepEqual(airPeak(hours, 40), { aqi: 72, category: 2, time: '3:00 PM' });
    assert.equal(airPeak(hours, 80), null);
    assert.equal(airPeak([], 40), null);
});

const aurora = (change: Partial<AuroraReport>): AuroraReport => ({
    stationName: 'Home', status: 'Ok', message: null, tonightKp: 4, kpNeeded: 5, possibleTonight: false, night: false, chanceNow: null, ...change,
});

test('the aurora line says why, and only when it\'s worth looking', () => {
    assert.equal(auroraText(aurora({})), null);
    assert.equal(auroraText(aurora({ possibleTonight: true, tonightKp: 6.33 })), 'Aurora possible tonight: Kp 6.3 forecast, about Kp 5 needed here');
    assert.match(auroraText(aurora({ night: true, chanceNow: 15 }))!, /visible now.*15%/);
    assert.equal(auroraText(aurora({ night: true, chanceNow: 5 })), null);
});

const gauge = (change: Partial<RiverGauge>): RiverGauge => ({
    id: 'AUBM1', name: 'Androscoggin River at Auburn', miles: 15.6, stageFt: 3.82, flowCfs: 4540,
    observedAt: '2026-10-30T15:15:00Z', category: 'no_flooding', stages: null, crest: null, ...change,
});

test('a gauge shows its level, flow and flood stage', () => {
    const rows = riverRows(gauge({ stages: { action: 11, minor: 14, moderate: 17, major: 20 } }));
    assert.deepEqual(rows, [['Level', '3.8 ft, below flood stage'], ['Flow', '4,540 cfs'], ['Flood stage', '14.0 ft']]);
});

test('a forecast crest in flood says so', () => {
    const rows = riverRows(gauge({ crest: { stageFt: 14.5, flowCfs: 50000, at: '2026-10-31T06:00:00Z', category: 'minor' } }));
    assert.match(rows.find(([label]) => label === 'Forecast crest')![1], /^14\.5 ft, minor flooding, /);
});

test('a flow-only gauge shows cfs as its level', () => {
    assert.deepEqual(riverRows(gauge({ stageFt: null, flowCfs: 2481, category: 'not_defined' })), [['Level', '2,481 cfs']]);
});
