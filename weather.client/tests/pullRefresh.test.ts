import { test } from 'node:test';
import assert from 'node:assert/strict';
import { pullDistance, pullReady, pullThreshold } from '../src/pullRefresh.ts';

test('a downward drag pulls half as far as the finger moves', () => {
    assert.equal(pullDistance(0, 60), 30);
});

test('upward and mostly sideways drags never pull', () => {
    assert.equal(pullDistance(0, -50), 0);
    assert.equal(pullDistance(90, 60), 0);
    assert.equal(pullDistance(-90, 60), 0);
});

test('the pull stops at its limit', () => {
    assert.equal(pullDistance(0, 1000), 110);
});

test('letting go refreshes only past the threshold', () => {
    assert.equal(pullReady(pullDistance(0, pullThreshold * 2 - 2)), false);
    assert.equal(pullReady(pullDistance(0, pullThreshold * 2)), true);
});
