import { timeTicks, valueScale } from '../chartTicks';

export interface ChartSeries {
    label: string;
    colour: string;
    values: (number | null)[];
}

interface StationChartProps {
    title: string;
    range: string;
    unit: string;
    times: string[];
    series: ChartSeries[];
    maxGapMinutes: number;
    /** The steps the value axis can be labelled in. */
    steps: number[];
    zeroBased?: boolean;
    digits?: number;
}

const width = 600;
const height = 180;
const left = 44;
const right = 8;
const top = 8;
const bottom = 22;
const minuteMs = 60 * 1000;

function StationChart({ title, range, unit, times, series, maxGapMinutes, steps, zeroBased = false, digits = 0 }: StationChartProps) {
    const maxGapMs = maxGapMinutes * minuteMs;
    const timestamps = times.map(time => Date.parse(time));
    const values = series.flatMap(line => line.values).filter(value => value !== null);

    if (values.length === 0) {
        return <p>This station does not report this.</p>;
    }

    const start = timestamps[0];
    const end = timestamps[timestamps.length - 1];
    const scale = valueScale(Math.max(...values), steps, zeroBased ? 0 : Math.min(...values));

    function x(time: number) {
        return left + (end === start ? 0 : (time - start) / (end - start)) * (width - left - right);
    }

    function y(value: number) {
        return height - bottom - (value - scale.min) / (scale.max - scale.min) * (height - top - bottom);
    }

    // A line breaks at missing readings and at gaps in the data.
    function path(line: (number | null)[]) {
        const commands: string[] = [];
        let drawing = false;

        line.forEach((value, index) => {
            if (value === null) {
                drawing = false;
                return;
            }

            const gap = index > 0 && timestamps[index] - timestamps[index - 1] > maxGapMs;
            const point = `${x(timestamps[index]).toFixed(1)} ${y(value).toFixed(1)}`;
            commands.push(`${drawing && !gap ? 'L' : `M${point} L`}${point}`);
            drawing = true;
        });

        return commands.join(' ');
    }

    const ticks = timeTicks(start, end);
    const summary = series
        .map(line => `${line.label}: latest ${line.values.findLast(value => value !== null)?.toFixed(digits) ?? 'none'} ${unit}`)
        .join(', ');

    return (
        <>
            <svg viewBox={`0 0 ${width} ${height}`} role="img" aria-label={`${title}, ${range}. ${summary}`}>
                {scale.ticks.map(({ value, label }) =>
                    <g key={label}>
                        <line className="chart-grid" x1={left} x2={width - right} y1={y(value)} y2={y(value)} />
                        <text className="chart-label" x={left - 6} y={y(value) + 4} textAnchor="end">{label}</text>
                    </g>
                )}
                {ticks.map(tick =>
                    <text key={tick.time} className="chart-label" x={x(tick.time)} y={height - 6} textAnchor="middle">
                        {tick.label}
                    </text>
                )}
                {series.map(line =>
                    <path key={line.label} className="chart-line" d={path(line.values)} style={{ stroke: line.colour }} />
                )}
            </svg>
            <p className="chart-legend">
                {series.map(line =>
                    <span key={line.label}><i style={{ background: line.colour }} />{line.label}</span>
                )}
                <span>{unit}</span>
            </p>
        </>
    );
}

export default StationChart;
