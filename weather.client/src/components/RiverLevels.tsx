import { fetchRivers } from '../api/nearby';
import { floodScale, riverRows } from '../nearby';
import { useNearby } from '../useNearby';

// The server keeps the gauge list for 15 minutes.
const refreshMs = 15 * 60 * 1000;

/** The nearest river gauges, in the almanac. Hidden when there are none or they can't be loaded. */
function RiverLevels({ station }: { station: string }) {
    const report = useNearby(station, fetchRivers, refreshMs);

    if (report?.status !== 'Ok' || report.gauges.length === 0) {
        return null;
    }

    return (
        <>
            <div className="almanac-sky river-levels">
                {report.gauges.map(gauge => {
                    const scale = floodScale[gauge.category];
                    return (
                        <div key={gauge.id}>
                            <h3>
                                {scale !== null && <span className={`scale-dot scale-${scale}`} aria-hidden="true" />}
                                <a href={`https://water.noaa.gov/gauges/${encodeURIComponent(gauge.id)}`}>{gauge.name}</a>
                                <span className="river-miles"> {Math.round(gauge.miles)} mi</span>
                            </h3>
                            <dl>
                                {riverRows(gauge).map(([label, value]) =>
                                    <div key={label}>
                                        <dt>{label}</dt>
                                        <dd>{value}</dd>
                                    </div>
                                )}
                            </dl>
                        </div>
                    );
                })}
            </div>
            <p className="almanac-source">
                River levels and forecasts from the <a href="https://water.noaa.gov/">National Water Prediction Service</a>. Times are in your device's time zone.
            </p>
        </>
    );
}

export default RiverLevels;
