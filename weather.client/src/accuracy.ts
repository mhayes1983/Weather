import type { Unit } from './temperature.ts';

// Under half a degree either way isn't worth calling warm or cold.
const biasFromF = 0.5;

/**
 * One error cell, such as "2.1° warm". Core works in °F, so in Celsius the difference is 5/9 of it,
 * like any other temperature difference.
 */
export function accuracyCell(error: number | null, bias: number | null, unit: Unit): string {
    if (error === null) {
        return '—';
    }

    const scale = unit === 'C' ? 5 / 9 : 1;
    const lean = bias === null || Math.abs(bias) < biasFromF ? '' : bias > 0 ? ' warm' : ' cold';
    return `${(error * scale).toFixed(1)}°${lean}`;
}

/** The dates covered, such as "Dec 5 to Dec 11", read as text so the browser's time zone can't move them. */
export function accuracyRange(dates: string[]): string {
    if (dates.length === 0) {
        return '';
    }

    const label = (date: string) => {
        const [year, month, day] = date.split('-').map(Number);
        return new Date(year, month - 1, day).toLocaleDateString([], { month: 'short', day: 'numeric' });
    };

    return dates.length === 1 ? label(dates[0]) : `${label(dates[0])} to ${label(dates[dates.length - 1])}`;
}
