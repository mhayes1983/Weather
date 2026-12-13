import { useEffect, useState } from 'react';
import { fetchStation, fetchStationWeek, type StationReport, type StationWeekHistory } from '../api/station';
import { stationWarnings } from '../stationCards';
import { stationName } from '../stationNames';
import CurrentConditions from '../components/CurrentConditions';
import StationCharts from '../components/StationCharts';
import StationAlerts from '../components/StationAlerts';
import Nowcast from '../components/Nowcast';
import OutdoorAir from '../components/OutdoorAir';
import StationAlmanac from '../components/StationAlmanac';
import { useSortableLayout } from '../useSortableLayout';
import StationHeader, { type StationControls } from '../components/StationHeader';
import type { Unit } from '../temperature';
import type { Route } from '../useRoute';

const refreshMs = 60_000;
// The server keeps a week for 30 minutes, so asking more often would only return the same one.
const weekRefreshMs = 30 * 60_000;

interface StationPageProps {
    selected: string;
    stationControls: StationControls;
    unit: Unit;
    onNavigate: (route: Route) => void;
}

function StationPage({ selected, stationControls, unit, onNavigate }: StationPageProps) {
    const [report, setReport] = useState<StationReport>();
    const [error, setError] = useState<string>();
    const [shownStation, setShownStation] = useState(selected);
    // The week loads only when chosen, and isn't saved, so every visit starts on the last 24 hours.
    const [showWeek, setShowWeek] = useState(false);
    // The almanac and outdoor air keep their place below the charts, but collapse like the other cards.
    const extras = useSortableLayout('stationExtras', ['Almanac', 'Outdoor air']);
    const [week, setWeek] = useState<StationWeekHistory>();
    const [weekError, setWeekError] = useState<string>();

    // Clearing the report stops old readings appearing under the new station.
    if (selected !== shownStation) {
        setShownStation(selected);
        setReport(undefined);
        setError(undefined);
        setShowWeek(false);
        setWeek(undefined);
        setWeekError(undefined);
    }

    useEffect(() => {
        if (!showWeek) {
            return;
        }

        const controller = new AbortController();

        function loadWeek() {
            fetchStationWeek(selected, controller.signal)
                .then(data => {
                    setWeek(data);
                    setWeekError(undefined);
                })
                .catch((reason: Error) => {
                    if (!controller.signal.aborted) {
                        setWeekError(reason.message);
                    }
                });
        }

        function loadWeekIfVisible() {
            if (!document.hidden) {
                loadWeek();
            }
        }

        loadWeek();
        const timer = window.setInterval(loadWeekIfVisible, weekRefreshMs);

        return () => {
            controller.abort();
            window.clearInterval(timer);
        };
    }, [selected, showWeek]);

    useEffect(() => {
        const controller = new AbortController();

        function load() {
            fetchStation(selected, controller.signal)
                .then(data => {
                    setReport(data);
                    setError(undefined);
                })
                .catch((reason: Error) => {
                    if (!controller.signal.aborted) {
                        setError(reason.message);
                    }
                });
        }

        function loadIfVisible() {
            if (!document.hidden) {
                load();
            }
        }

        load();
        const timer = window.setInterval(loadIfVisible, refreshMs);
        document.addEventListener('visibilitychange', loadIfVisible);

        return () => {
            controller.abort();
            window.clearInterval(timer);
            document.removeEventListener('visibilitychange', loadIfVisible);
        };
    }, [selected]);

    const current = report?.current;
    const history = showWeek ? week?.history ?? [] : report?.history ?? [];
    const range = showWeek ? 'last 7 days' : report?.historyRange === 'Today' ? 'today' : 'last 24 hours';
    const maxGapMinutes = (showWeek ? week?.historyMaxGapMinutes : report?.historyMaxGapMinutes) ?? 30;
    // An Ok week with a message is last good data, which must say so like any other.
    const weekMessage = showWeek ? weekError ?? week?.message : null;
    const warnings = current ? stationWarnings(current) : [];

    return (
        <main>
            <StationHeader {...stationControls}>
                <h1>{stationName(stationControls.stationNames, selected, current?.stationName ?? undefined) ?? 'Weather Station'}</h1>
                {current && <p className="location">Updated {new Date(current.observedAt).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })}</p>}
                {report?.modelled && <p className="location">Modelled estimate, not measured</p>}
            </StationHeader>

            <StationAlerts station={selected} onNavigate={onNavigate} />
            {report && report.status !== 'NeedsKey' && <Nowcast station={selected} />}

            {error && <p className="error" role="alert">{error}</p>}
            {!report && !error && <p>Loading station…</p>}
            {report?.status === 'NeedsKey' && <p className="error" role="alert">Add your {report.source} key to see station data.</p>}
            {report && report.status !== 'Ok' && report.status !== 'NeedsKey' && <p className="error" role="alert">{report.message}</p>}
            {warnings.map(warning => <p key={warning} className="error" role="alert">{warning}</p>)}

            {current && report &&
                <CurrentConditions
                    reading={current}
                    sky={report.sky}
                    trends={report.trends}
                    derived={report.derived ?? null}
                    range={report.historyRange}
                    unit={unit}
                />}

            {report?.historyMessage && !showWeek && <p className="error" role="alert">History: {report.historyMessage}</p>}
            {report && report.status !== 'NeedsKey' &&
                <div className="chart-span" role="group" aria-label="Chart range">
                    <button type="button" aria-pressed={!showWeek} onClick={() => setShowWeek(false)}>
                        {report.historyRange === 'Today' ? 'Today' : '24 hours'}
                    </button>
                    <button type="button" aria-pressed={showWeek} onClick={() => setShowWeek(true)}>7 days</button>
                </div>}
            {weekMessage && <p className="error" role="alert">7-day history: {weekMessage}</p>}
            {showWeek && !week && !weekError && <p>Loading 7 days…</p>}
            {/* The week is cached for up to 30 minutes, so its newest point says how current it is. */}
            {showWeek && week && week.history.length > 0 &&
                <p className="location">7 days up to {new Date(week.history[week.history.length - 1].time).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })}</p>}
            {history.length > 0 && <StationCharts history={history} range={range} unit={unit} maxGapMinutes={maxGapMinutes} />}

            {/* The almanac needs only the station's location, so it still shows while the station is offline. */}
            {report && report.status !== 'NeedsKey' &&
                <div className="almanac-row">
                    <StationAlmanac station={selected} unit={unit} layout={extras} />
                    <OutdoorAir station={selected} layout={extras} />
                </div>}

            {current &&
                <footer className="attribution">
                    {report?.modelled
                        ? <>Modelled data by <a href="https://open-meteo.com/">Open-Meteo.com</a> (<a href="https://creativecommons.org/licenses/by/4.0/">CC BY 4.0</a>)</>
                        : <>Station data from {report?.source}{report?.sky && <>. Sky conditions modelled by <a href="https://open-meteo.com/">Open-Meteo.com</a> (<a href="https://creativecommons.org/licenses/by/4.0/">CC BY 4.0</a>)</>}</>}
                </footer>}
        </main>
    );
}

export default StationPage;
