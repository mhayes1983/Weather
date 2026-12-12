/** Errors are mean °F differences, forecast minus measured: absolute for how far off, bias for warm (above 0) or cold. */
export interface AccuracyScore {
    lowError: number | null;
    lowBias: number | null;
    lowCount: number;
    highError: number | null;
    highBias: number | null;
    highCount: number;
}

/** `near` is forecasts made 1 to 3 days ahead, and `far` 4 to 7. */
export interface ModelAccuracy {
    id: string;
    label: string;
    near: AccuracyScore | null;
    far: AccuracyScore | null;
}

export interface AccuracyReport {
    stationName: string;
    status: 'Ok' | 'NeedsKey' | 'Error';
    /** With an Ok status, it says the station's history is last good data. */
    message: string | null;
    dates: string[];
    models: ModelAccuracy[];
}

export async function fetchAccuracy(station: string, signal: AbortSignal): Promise<AccuracyReport> {
    const response = await fetch(`/api/accuracy?station=${encodeURIComponent(station)}`, { signal });
    if (!response.ok) {
        const problem = await response.json().catch(() => null) as { detail?: string } | null;
        throw new Error(problem?.detail ?? 'How the models have done could not be loaded.');
    }

    return await response.json() as AccuracyReport;
}
