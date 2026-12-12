import assert from 'node:assert/strict';
import { test } from 'node:test';
import { timeTicks } from '../src/chartTicks.ts';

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
