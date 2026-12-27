import assert from 'node:assert/strict';
import { test } from 'node:test';
import { inchSteps, mphSteps, timeTicks, valueScale } from '../src/chartTicks.ts';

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

const labels = (largest: number, steps: number[]) => valueScale(largest, steps).ticks.map(tick => tick.label);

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
