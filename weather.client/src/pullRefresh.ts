/** How far the indicator moves, in pixels, before letting go refreshes. */
export const pullThreshold = 70;

const maxPull = 110;

// The indicator moves half as far as the finger, as native pull to refresh does, so a scroll that only
// starts downward doesn't refresh by accident.
const damping = 0.5;

/**
 * How far a drag from the top of the page pulls the indicator: nothing for a drag that's mostly sideways
 * (the menu swipe) or upward.
 */
export function pullDistance(deltaX: number, deltaY: number): number {
    if (deltaY <= 0 || Math.abs(deltaX) > deltaY) {
        return 0;
    }

    return Math.min(maxPull, deltaY * damping);
}

export function pullReady(distance: number) {
    return distance >= pullThreshold;
}
