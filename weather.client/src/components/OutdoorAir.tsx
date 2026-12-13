import { fetchAir, type AirForecastDay } from '../api/nearby';
import { formatDate } from '../localTime';
import { airPeak } from '../nearby';
import { useNearby } from '../useNearby';
import type { SortableLayout } from '../useSortableLayout';
import SortablePanel from './SortablePanel';

const refreshMs = 15 * 60 * 1000;

function Dot({ category }: { category: number }) {
    return <span className={`scale-dot scale-${category}`} aria-hidden="true" />;
}

function forecastLabel(day: AirForecastDay) {
    const value = day.aqi === null ? day.categoryName : `${day.aqi}, ${day.categoryName}`;
    const lead = day.pollutant ? ` (${day.pollutant})` : '';
    return `${value}${lead}${day.actionDay ? '. Air quality alert' : ''}`;
}

/** Outdoor air near the station, apart from any indoor sensor it has. Hidden when it can't be loaded. */
function OutdoorAir({ station, layout }: { station: string; layout: SortableLayout }) {
    const report = useNearby(station, fetchAir, refreshMs);
    const current = report?.status === 'Ok' ? report.current : null;

    if (!report || !current) {
        return null;
    }

    const peak = airPeak(report.hours, current.aqi);

    return (
        <SortablePanel id="Outdoor air" className="station-card air-card" layout={layout} movable={false}>
            <p className="air-now">
                <Dot category={current.category} />
                <strong>{current.aqi}</strong> {current.categoryName}
                {current.pollutant && <span className="air-pollutant">, mostly {current.pollutant}</span>}
            </p>
            <dl>
                {peak &&
                    <div>
                        <dt>Next 24 hours</dt>
                        <dd><Dot category={peak.category} /> Up to {peak.aqi} around {peak.time}</dd>
                    </div>}
                {report.forecast.map(day =>
                    <div key={day.date}>
                        <dt>{formatDate(day.date, { weekday: 'long' })}</dt>
                        <dd><Dot category={day.category} /> {forecastLabel(day)}</dd>
                    </div>
                )}
            </dl>
            <p className="almanac-source">
                US Air Quality Index.{' '}
                {current.modelled
                    ? <>Modelled by <a href="https://open-meteo.com/">Open-Meteo.com</a> from CAMS, not measured.</>
                    : <>Measured by <a href="https://www.airnow.gov/">AirNow</a>{current.area && ` for ${current.area}`}{current.observedAt && `, ${current.observedAt.replace('T', ' ')}`}.</>}
                {report.hours.length > 0 && !current.modelled && <> The next 24 hours are modelled by <a href="https://open-meteo.com/">Open-Meteo.com</a>.</>}
                {/* With a key but no reading nearby, the daily forecast can still come from AirNow. */}
                {report.forecast.length > 0 && current.modelled && <> Daily forecast from <a href="https://www.airnow.gov/">AirNow</a>.</>}
            </p>
        </SortablePanel>
    );
}

export default OutdoorAir;
