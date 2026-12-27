import assert from 'node:assert/strict';
import { test } from 'node:test';
import { inchSteps, mphSteps, stationSteps, timeTicks, valueScale } from '../src/chartTicks.ts';

const hourMs = 60 * 60 * 1000;

test('a day is labelled every 6 hours', () => {
    const end = Date.UTC(2026, 10, 8, 12);
    const ticks = timeTicks(end - 24 * hourMs, end);

    assert.equal(ticks.length, 5);
    assert.ok(ticks.every(tick => tick.time % (6 * hourMs) === 0));
});

test('a week is labelled at each local midnight', () => {
    const end = Date.UTC(2026, 10, 8, 12);
    const ticks = timeTicks(end - 7 * 24 * hourMs, end);

    assert.equal(ticks.length, 7);
    assert.ok(ticks.every(tick => {
        const date = new Date(tick.time);
        return date.getHours() === 0 && date.getMinutes() === 0;
    }));
});

const labels = (largest: number, steps: number[], smallest?: number) => valueScale(largest, steps, smallest).ticks.map(tick => tick.label);

test('gusts are labelled in round numbers up to the step above the strongest', () => {
    assert.deepEqual(labels(44, mphSteps), ['0', '10', '20', '30', '40', '50']);
    assert.deepEqual(labels(55, mphSteps), ['0', '15', '30', '45', '60']);
    assert.deepEqual(labels(10, mphSteps), ['0', '5', '10']);
});

test('inches are labelled in round numbers, with smaller steps for light amounts', () => {
    assert.deepEqual(labels(0.1, inchSteps), ['0.00', '0.05', '0.10']);
    assert.deepEqual(labels(0.88, inchSteps), ['0.00', '0.25', '0.50', '0.75', '1.00']);
    assert.deepEqual(labels(1.37, inchSteps), ['0.0', '0.5', '1.0', '1.5']);
    assert.deepEqual(labels(12.3, inchSteps), ['0', '5', '10', '15']);
});

test('the axis always reaches the largest value, and rounding error adds no step', () => {
    assert.equal(valueScale(0.1 + 0.2, inchSteps).max, 0.3);
    for (const largest of [0.1, 0.26, 0.51, 2.51, 5.01, 25.1, 80, 300]) {
        assert.ok(valueScale(largest, inchSteps).max >= largest);
        assert.ok(valueScale(largest, mphSteps).max >= largest);
    }
});

test('an axis that starts above or below zero is labelled in round numbers too', () => {
    assert.deepEqual(labels(44.2, stationSteps.degrees, 30.6), ['30', '35', '40', '45']);
    assert.deepEqual(labels(6.8, stationSteps.degrees, -3.4), ['-5', '0', '5', '10']);
    assert.deepEqual(labels(30.17, stationSteps.pressure, 29.84), ['29.8', '29.9', '30.0', '30.1', '30.2']);
    assert.deepEqual(labels(99, stationSteps.humidity, 98), ['98', '99']);
});

test('a flat line still gets an axis, never above 100% humidity', () => {
    assert.deepEqual(labels(100, stationSteps.humidity, 100), ['99', '100']);
    assert.deepEqual(labels(0, inchSteps), ['0.00', '0.05']);
    assert.deepEqual(labels(0, stationSteps.degrees, 0), ['0.0', '0.5']);
});
