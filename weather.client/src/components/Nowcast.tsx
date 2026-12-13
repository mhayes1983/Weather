import { fetchNowcast } from '../api/nearby';
import { nowcastText } from '../nearby';
import { useNearby } from '../useNearby';

// The server keeps each forecast for 15 minutes; the line is worked out afresh each time.
const refreshMs = 5 * 60 * 1000;

/** Rain or snow in the next hour, hidden when none is expected or it can't be loaded. */
function Nowcast({ station }: { station: string }) {
    const report = useNearby(station, fetchNowcast, refreshMs);
    const text = report ? nowcastText(report) : null;

    if (!text) {
        return null;
    }

    return (
        <p className="nowcast" role="status">
            {text}
            <span className="nowcast-source"> · modelled by <a href="https://open-meteo.com/">Open-Meteo</a></span>
        </p>
    );
}

export default Nowcast;
