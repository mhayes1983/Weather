/**
 * Material You in the app: the wallpaper's tones (from Android 12) replace the neutral colours and add --accent, in
 * the Auto theme only. Light and Dark set data-theme, which these rules skip, and the site never loads this.
 */
export type Tones = Record<string, string>;

const needed = ['a1-200', 'a1-600', 'n1-10', 'n1-50', 'n1-900', 'n2-50', 'n2-100', 'n2-200', 'n2-700', 'n2-800'];

const colour = /^#[0-9a-f]{6}$/i;

/** Null when any tone is missing or malformed, so the page keeps its own colours rather than a partial set. */
export function dynamicColorCss(tones: Tones | null): string | null {
    if (!tones || needed.some(name => !colour.test(tones[name] ?? ''))) {
        return null;
    }

    return `:root:not([data-theme]) {
  --bg: ${tones['n1-10']};
  --surface: ${tones['n2-50']};
  --border: ${tones['n2-100']};
  --text: ${tones['n2-700']};
  --text-strong: ${tones['n1-900']};
  --accent: ${tones['a1-600']};
}
@media (prefers-color-scheme: dark) {
  :root:not([data-theme]) {
    --bg: ${tones['n1-900']};
    --surface: ${tones['n2-800']};
    --border: ${tones['n2-700']};
    --text: ${tones['n2-200']};
    --text-strong: ${tones['n1-50']};
    --accent: ${tones['a1-200']};
  }
}`;
}

/** Adds the rules once; Android restarts the app when the wallpaper's colours change, so they're read at start. */
export function applyDynamicColors(css: string | null) {
    if (!css || document.getElementById('dynamic-colors')) {
        return;
    }

    const style = document.createElement('style');
    style.id = 'dynamic-colors';
    style.textContent = css;
    document.head.append(style);
}
