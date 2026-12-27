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
    /** The bottom of the axis: the smallest value, rounded down to a whole step. */
    min: number;
    /** The top of the axis: the largest value, rounded up to a whole step. */
    max: number;
    ticks: { value: number; label: string }[];
}

/** Steps for inches of snow, rain or ice. The smallest are for light amounts, which 0.25 would squash. */
export const inchSteps = [0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 20, 50];

/** Steps for gusts in mph. */
export const mphSteps = [5, 10, 15, 20, 25, 50];

/** Steps for each kind of station chart. Degrees are the same in °F and °C. */
export const stationSteps = {
    degrees: [0.5, 1, 2, 5, 10, 20, 50],
    wind: [2, 5, 10, 15, 20, 25, 50],
    pressure: [0.02, 0.05, 0.1, 0.2, 0.5, 1],
    humidity: [1, 2, 5, 10, 20],
    uv: [1, 2, 3, 5],
    solar: [10, 20, 50, 100, 200, 250, 500],
};

const maxIntervals = 5;

/** An axis in round numbers, from 0 unless given a smallest value, using the smallest step that needs five or fewer. */
export function valueScale(largest: number, steps: number[], smallest = 0): ValueScale {
    // The allowance keeps a total such as 0.1 + 0.2, a hair over 0.3, from adding an empty step.
    const first = (step: number) => Math.floor(smallest / step + 1e-9);
    const last = (step: number) => Math.ceil(largest / step - 1e-9);
    const step = steps.find(candidate => last(candidate) - first(candidate) <= maxIntervals) ?? steps[steps.length - 1];
    let [from, to] = [first(step), last(step)];
    if (from === to) {
        // One flat value still needs an axis. It grows downward, so humidity never shows over 100%, except from 0.
        if (to === 0) {
            to++;
        } else {
            from--;
        }
    }

    const digits = String(step).split('.')[1]?.length ?? 0;
    const ticks = Array.from({ length: to - from + 1 }, (_, index) => {
        const label = ((from + index) * step).toFixed(digits);
        return { value: Number(label), label };
    });

    return { min: ticks[0].value, max: ticks[ticks.length - 1].value, ticks };
}
