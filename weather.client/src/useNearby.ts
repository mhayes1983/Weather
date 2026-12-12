import { useEffect, useState } from 'react';

/**
 * Loads a nearby report for the station and again every few minutes while the page is visible. A
 * failure gives undefined, because these reports only add detail and hide themselves.
 */
export function useNearby<T>(station: string, fetcher: (station: string, signal: AbortSignal) => Promise<T>, refreshMs: number): T | undefined {
    const [report, setReport] = useState<T>();
    const [shownStation, setShownStation] = useState(station);

    // Clearing it stops another station's report appearing under this one.
    if (station !== shownStation) {
        setShownStation(station);
        setReport(undefined);
    }

    useEffect(() => {
        const controller = new AbortController();

        function load() {
            fetcher(station, controller.signal)
                .then(setReport)
                .catch(() => {
                    if (!controller.signal.aborted) {
                        setReport(undefined);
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
        return () => {
            controller.abort();
            window.clearInterval(timer);
        };
    }, [station, fetcher, refreshMs]);

    return report;
}
