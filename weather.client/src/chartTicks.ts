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

export interface ValueScale {
    /** The top of the axis: the largest value, rounded up to a whole step. */
    max: number;
    ticks: { value: number; label: string }[];
}

/** Steps for inches of snow, rain or ice. The smallest are for light amounts, which 0.25 would squash. */
export const inchSteps = [0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 20, 50];

/** Steps for gusts in mph. */
export const mphSteps = [5, 10, 15, 20, 25, 50];

const maxIntervals = 5;

/** An axis from 0 in round numbers, using the smallest step that covers the largest value in five or fewer. */
export function valueScale(largest: number, steps: number[]): ValueScale {
    // The allowance keeps a total such as 0.1 + 0.2, a hair over 0.3, from adding an empty step.
    const intervals = (step: number) => Math.max(1, Math.ceil(largest / step - 1e-9));
    const step = steps.find(candidate => intervals(candidate) <= maxIntervals) ?? steps[steps.length - 1];
    const digits = String(step).split('.')[1]?.length ?? 0;
    const ticks = Array.from({ length: intervals(step) + 1 }, (_, index) => {
        const label = (index * step).toFixed(digits);
        return { value: Number(label), label };
    });

    return { max: ticks[ticks.length - 1].value, ticks };
}
