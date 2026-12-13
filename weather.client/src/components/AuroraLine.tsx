import { fetchAurora } from '../api/nearby';
import { auroraText } from '../nearby';
import { useNearby } from '../useNearby';

const refreshMs = 30 * 60 * 1000;

/** A line in the almanac when the aurora might be seen. Hidden otherwise, or when it can't be loaded. */
function AuroraLine({ station }: { station: string }) {
    const report = useNearby(station, fetchAurora, refreshMs);
    const text = report ? auroraText(report) : null;

    if (!text) {
        return null;
    }

    return (
        <p className="almanac-departure aurora-line">
            {text}. A rough guide from <a href="https://www.swpc.noaa.gov/products/aurora-30-minute-forecast">NOAA's Space Weather Prediction Center</a>; clouds and city lights also matter.
        </p>
    );
}

export default AuroraLine;
