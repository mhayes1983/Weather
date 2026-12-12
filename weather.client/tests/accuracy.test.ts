import assert from 'node:assert/strict';
import { test } from 'node:test';
import { accuracyCell, accuracyRange } from '../src/accuracy.ts';

test('an error says which way it leaned', () => {
    assert.equal(accuracyCell(2.1, 1.8, 'F'), '2.1° warm');
    assert.equal(accuracyCell(3, -3, 'F'), '3.0° cold');
});

test('a small bias is not called warm or cold', () => {
    assert.equal(accuracyCell(1.2, 0.3, 'F'), '1.2°');
});

test('Celsius differences are 5/9 of Fahrenheit ones', () => {
    assert.equal(accuracyCell(1.8, -1.8, 'C'), '1.0° cold');
});

test('no score is a dash', () => {
    assert.equal(accuracyCell(null, null, 'F'), '—');
});

test('the dates read as text, whatever the time zone', () => {
    const range = accuracyRange(['2026-12-05', '2026-12-06', '2026-12-11']);
    assert.match(range, /5.* to .*11/);
    assert.equal(accuracyRange([]), '');
});
