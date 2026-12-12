import { useEffect, useState } from 'react';
import { fetchAccuracy, type AccuracyReport, type AccuracyScore } from '../api/accuracy';
import { accuracyCell, accuracyRange } from '../accuracy';
import type { Unit } from '../temperature';

interface ModelAccuracyProps {
    station: string;
    /** The name this browser gives the station, if any, which wins over the server's. */
    stationLabel: string | undefined;
    unit: Unit;
}

function Cells({ score, unit }: { score: AccuracyScore | null; unit: Unit }) {
    return (
        <>
            <td title={score ? `${score.lowCount} comparisons` : undefined}>{accuracyCell(score?.lowError ?? null, score?.lowBias ?? null, unit)}</td>
            <td title={score ? `${score.highCount} comparisons` : undefined}>{accuracyCell(score?.highError ?? null, score?.highBias ?? null, unit)}</td>
        </>
    );
}

/**
 * How Open-Meteo's models did at the station over the last week. It loads only when opened,
 * because a week of Ambient Weather history is several calls.
 */
function ModelAccuracy({ station, stationLabel, unit }: ModelAccuracyProps) {
    const [open, setOpen] = useState(false);
    const [report, setReport] = useState<AccuracyReport>();
    const [error, setError] = useState<string>();
    const [shownStation, setShownStation] = useState(station);

    if (station !== shownStation) {
        setShownStation(station);
        setReport(undefined);
        setError(undefined);
    }

    useEffect(() => {
        if (!open) {
            return;
        }

        const controller = new AbortController();
        fetchAccuracy(station, controller.signal)
            .then(data => {
                setReport(data);
                setError(undefined);
            })
            .catch((reason: Error) => {
                if (!controller.signal.aborted) {
                    setError(reason.message);
                }
            });

        return () => controller.abort();
    }, [open, station]);

    const name = stationLabel ?? report?.stationName;

    return (
        <details className="station-card collapsible-card accuracy-card" open={open} onToggle={event => setOpen(event.currentTarget.open)}>
            <summary><h2>How the models have done</h2></summary>
            {open && !report && !error && <p>Loading the last week…</p>}
            {error && <p className="error" role="alert">{error}</p>}
            {report && report.status !== 'Ok' &&
                <p className="error" role="alert">{report.status === 'NeedsKey' ? 'Add the station\'s key to compare forecasts with it.' : report.message}</p>}
            {report?.status === 'Ok' &&
                <>
                    <p className="table-note">
                        Each model's morning lows and afternoon highs at {name}, {accuracyRange(report.dates)}, against what the station measured.
                        Each number is how far off it was on average; warm or cold says which way it leaned.
                    </p>
                    {report.message && <p className="error" role="alert">{report.message}</p>}
                    {report.models.length === 0
                        ? <p>There weren't enough complete days to compare.</p>
                        : <div className="table-scroll">
                            <table className="accuracy-table">
                                <thead>
                                    <tr>
                                        <th scope="col" rowSpan={2}>Model</th>
                                        <th scope="colgroup" colSpan={2}>1 to 3 days ahead</th>
                                        <th scope="colgroup" colSpan={2}>4 to 7 days ahead</th>
                                    </tr>
                                    <tr>
                                        <th scope="col">Low</th>
                                        <th scope="col">High</th>
                                        <th scope="col">Low</th>
                                        <th scope="col">High</th>
                                    </tr>
                                </thead>
                                <tbody>
                                    {report.models.map(model =>
                                        <tr key={model.id}>
                                            <th scope="row">{model.label}</th>
                                            <Cells score={model.near} unit={unit} />
                                            <Cells score={model.far} unit={unit} />
                                        </tr>
                                    )}
                                </tbody>
                            </table>
                        </div>}
                    <p className="almanac-source">
                        Past forecasts from Open-Meteo's Previous Runs, so only its models are scored: the others would need their forecasts kept,
                        and nothing is stored. A week is a small sample, so treat it as a guide.
                    </p>
                </>}
        </details>
    );
}

export default ModelAccuracy;
