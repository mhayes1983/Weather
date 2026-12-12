import assert from 'node:assert/strict';
import { test } from 'node:test';
import { dynamicColorCss } from '../src/dynamicColors.ts';

const tones = Object.fromEntries(
    ['a1-200', 'a1-600', 'n1-10', 'n1-50', 'n1-900', 'n2-50', 'n2-100', 'n2-200', 'n2-700', 'n2-800'].map((name, index) => [name, `#00000${index}`]));

test('sets light and dark colours for the Auto theme only', () => {
    const css = dynamicColorCss(tones)!;

    assert.match(css, /^:root:not\(\[data-theme\]\) \{/);
    assert.match(css, /--bg: #000002;/);
    assert.match(css, /@media \(prefers-color-scheme: dark\) \{\n {2}:root:not\(\[data-theme\]\) \{\n {4}--bg: #000004;/);
    assert.equal(css.match(/--accent:/g)?.length, 2);
});

test('keeps the page colours without every tone', () => {
    assert.equal(dynamicColorCss(null), null);
    assert.equal(dynamicColorCss({ ...tones, 'n1-10': undefined as unknown as string }), null);
    assert.equal(dynamicColorCss({ ...tones, 'a1-600': 'red; } body { display: none' }), null);
});
