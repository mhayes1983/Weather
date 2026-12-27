import { useEffect, useState } from 'react';
import { fetchDailyForecast, type DailyForecastReport, type ForecastDay } from '../api/dailyForecast';
import ForecastDiscussion from '../components/ForecastDiscussion';
import RouteLink from '../components/RouteLink';
import StationHeader, { type StationControls } from '../components/StationHeader';
import { formatDate } from '../localTime';
import { snowAmount } from '../precipitation';
import { displayTemperature, type Unit } from '../temperature';
import { stationName } from '../stationNames';
import type { Route } from '../useRoute';
import { weatherIcon } from '../weatherIcons';
import { compass } from '../wind';

interface DailyForecastPageProps {
    station: string;
    stationControls: StationControls;
    unit: Unit;
    onNavigate: (route: Route) => void;
}

function DailyForecastPage({ station, stationControls, unit, onNavigate }: DailyForecastPageProps) {
    const [report, setReport] = useState<DailyForecastReport>();
    const [error, setError] = useState<string>();
    const [shownStation, setShownStation] = useState(station);

    // Clearing the report stops the old forecast appearing under the new station.
    if (station !== shownStation) {
        setShownStation(station);
        setReport(undefined);
        setError(undefined);
    }

    useEffect(() => {
        const controller = new AbortController();

        fetchDailyForecast(station, controller.signal)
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
    }, [station]);

    const days = report?.days ?? [];
    const lows = days.flatMap(day => day.lowF ?? []);
    const highs = days.flatMap(day => day.highF ?? []);
    const coldest = Math.min(...lows, ...highs);
    const warmest = Math.max(...lows, ...highs);
    const span = warmest - coldest || 1;
    const undergroundDays = days.filter(day => day.weatherUnderground).length;

    function temperature(fahrenheit: number | null) {
        return fahrenheit === null ? '—' : `${displayTemperature(fahrenheit, unit)}°`;
    }

    function dayContent(day: ForecastDay) {
        // Weather Underground's low is the following night's, so it can be above the high when it warms up overnight.
        const low = day.lowF ?? day.highF ?? coldest;
        const high = day.highF ?? day.lowF ?? coldest;
        const direction = compass(day.windDirectionDegrees);
        const snow = snowAmount(day.snowIn);

        return (
            <>
                <span className="daily-date">
                    {day.date === report?.today ? 'Today' : formatDate(day.date, { weekday: 'short', month: 'numeric', day: 'numeric' })}
                </span>
                <span className="daily-icon" aria-hidden="true">{weatherIcon(day.icon)}</span>
                <span className="daily-conditions">{day.conditions}</span>
                <span className="daily-rain">
                    {day.precipChancePercent ?? '—'}%
                    {day.precipIn !== null && day.precipIn > 0 && <> · <span>{day.precipIn.toFixed(2)} in</span></>}
                    {snow && <> · <span>{snow} snow</span></>}
                </span>
                <span className="daily-low">{temperature(day.lowF)}</span>
                <span className="daily-range" aria-hidden="true">
                    <span style={{
                        left: `${(Math.min(low, high) - coldest) / span * 100}%`,
                        width: `${Math.abs(high - low) / span * 100}%`,
                    }} />
                </span>
                <span className="daily-high">{temperature(day.highF)}</span>
                <span className="daily-wind">
                    {day.windMph === null ? '—' : `${Math.round(day.windMph)} mph`} {direction}
                </span>
            </>
        );
    }

    return (
        <main>
            <StationHeader {...stationControls}>
                <h1>Daily Forecast</h1>
                {report && <p className="location">{stationName(stationControls.stationNames, station, report.stationName)}</p>}
            </StationHeader>

            {error && <p className="error" role="alert">{error}</p>}
            {!report && !error && <p>Loading forecast…</p>}
            {report?.status === 'NeedsKey' && <p className="error" role="alert">Add your Weather Underground key to see this station's forecast.</p>}
            {report?.status === 'Error' && <p className="error" role="alert">{report.message}</p>}

            {days.length > 0 &&
                <>
                    <ol className="daily-list">
                        {days.map(day =>
                            <li key={day.date}>
                                {day.hasHourly
                                    ? <RouteLink className="daily-row" route={`/daily/${day.date}`} onNavigate={onNavigate}>{dayContent(day)}</RouteLink>
                                    : <div className="daily-row">{dayContent(day)}</div>}
                            </li>
                        )}
                    </ol>
                    <ForecastDiscussion station={station} />
                    <footer className="attribution">
                        {undergroundDays > 0 && <>First {undergroundDays} days by <a href="https://www.wunderground.com/">Weather Underground</a>. Later days, hours and sun times by </>}
                        {undergroundDays === 0 && 'Weather data by '}
                        <a href="https://open-meteo.com/">Open-Meteo.com</a> (<a href="https://creativecommons.org/licenses/by/4.0/">CC BY 4.0</a>)
                    </footer>
                </>}
        </main>
    );
}

export default DailyForecastPage;
