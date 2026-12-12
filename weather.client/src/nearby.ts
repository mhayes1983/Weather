import type { AirHour, AuroraReport, FloodCategory, NowcastReport, RiverGauge } from './api/nearby.ts';
import { formatTime } from './localTime.ts';

// The clock from local time text such as 2026-10-30T12:15-04:00, never shifted by the browser's zone.
function clock(text: string): string {
    return formatTime(text.slice(0, 16));
}

/** One line about the next hour, or null when nothing's expected. */
export function nowcastText(report: NowcastReport): string | null {
    if (report.status !== 'Ok' || report.kind === 'None' || !report.precipitation) {
        return null;
    }

    const what = report.precipitation === 'Mixed' ? 'rain and snow' : report.precipitation.toLowerCase();
    const described = report.intensity === 'Moderate' || !report.intensity ? what : `${report.intensity.toLowerCase()} ${what}`;
    const sentence = described[0].toUpperCase() + described.slice(1);

    switch (report.kind) {
        case 'Starting':
            return `${sentence} starting around ${clock(report.at!)}`;
        case 'Stopping':
            return `${sentence} easing around ${clock(report.at!)}`;
        default:
            return `${sentence} for at least the next hour`;
    }
}

/** The worst of the next 24 hours, if it's worse than now. */
export function airPeak(hours: AirHour[], currentAqi: number): { aqi: number; category: number; time: string } | null {
    const peak = hours.reduce<AirHour | null>((worst, hour) => worst === null || hour.aqi > worst.aqi ? hour : worst, null);
    return peak && peak.aqi > currentAqi ? { aqi: peak.aqi, category: peak.category, time: clock(peak.time) } : null;
}

export const airCategoryNames = ['Good', 'Moderate', 'Unhealthy for sensitive groups', 'Unhealthy', 'Very unhealthy', 'Hazardous'];

/** A line for the almanac, or null when it isn't worth looking. */
export function auroraText(report: AuroraReport): string | null {
    if (report.status !== 'Ok') {
        return null;
    }

    if (report.night && report.chanceNow !== null && report.chanceNow >= 10) {
        return `Aurora may be visible now, low in the northern sky (${report.chanceNow}% chance in view)`;
    }

    if (report.possibleTonight && report.tonightKp !== null) {
        return `Aurora possible tonight: Kp ${report.tonightKp.toFixed(1)} forecast, about Kp ${report.kpNeeded} needed here`;
    }

    return null;
}

const floodNames: Record<FloodCategory, string | null> = {
    no_flooding: 'below flood stage',
    action: 'action stage',
    minor: 'minor flooding',
    moderate: 'moderate flooding',
    major: 'major flooding',
    not_defined: null,
};

/** Which colour step a flood category uses, matching the AQI scale's order. */
export const floodScale: Record<FloodCategory, number | null> = {
    no_flooding: null,
    action: 2,
    minor: 3,
    moderate: 4,
    major: 5,
    not_defined: null,
};

function level(stageFt: number | null, flowCfs: number | null): string | null {
    return stageFt !== null ? `${stageFt.toFixed(1)} ft` : flowCfs !== null ? `${flowCfs.toLocaleString()} cfs` : null;
}

function dayTime(iso: string): string {
    return new Date(iso).toLocaleString([], { weekday: 'short', hour: 'numeric' });
}

/** The rows shown for a gauge. */
export function riverRows(gauge: RiverGauge): [string, string][] {
    const rows: [string, string][] = [];
    const now = level(gauge.stageFt, gauge.flowCfs);
    if (now) {
        const flood = floodNames[gauge.category];
        rows.push(['Level', flood ? `${now}, ${flood}` : now]);
    }

    if (gauge.stageFt !== null && gauge.flowCfs !== null) {
        rows.push(['Flow', `${gauge.flowCfs.toLocaleString()} cfs`]);
    }

    if (gauge.crest) {
        const crest = level(gauge.crest.stageFt, gauge.crest.flowCfs);
        const flood = gauge.crest.category ? floodNames[gauge.crest.category] : null;
        if (crest) {
            rows.push(['Forecast crest', `${crest}${flood && gauge.crest.category !== 'no_flooding' ? `, ${flood}` : ''}, ${dayTime(gauge.crest.at)}`]);
        }
    }

    if (gauge.stages?.minor != null) {
        rows.push(['Flood stage', `${gauge.stages.minor.toFixed(1)} ft`]);
    }

    return rows;
}
