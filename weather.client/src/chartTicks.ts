export interface TimeTick {
    time: number;
    label: string;
}

const hourMs = 60 * 60 * 1000;
const dayMs = 24 * hourMs;

/**
 * Labels along a chart's time axis: every 6 hours for a day, or each local midnight, by weekday,
 * for anything longer than two days, where hours would crowd together.
 */
export function timeTicks(start: number, end: number): TimeTick[] {
    const ticks: TimeTick[] = [];
    if (end - start > 2 * dayMs) {
        const midnight = new Date(start);
        midnight.setHours(24, 0, 0, 0);
        // Stepping by the calendar keeps ticks on midnight across a clock change.
        for (const day = midnight; day.getTime() <= end; day.setDate(day.getDate() + 1)) {
            ticks.push({ time: day.getTime(), label: day.toLocaleDateString([], { weekday: 'short' }) });
        }

        return ticks;
    }

    for (let tick = Math.ceil(start / (6 * hourMs)) * (6 * hourMs); tick <= end; tick += 6 * hourMs) {
        ticks.push({ time: tick, label: new Date(tick).toLocaleTimeString([], { hour: 'numeric' }) });
    }

    return ticks;
}
