import { useEffect, useRef, useState } from 'react';
import { pullDistance, pullReady } from './pullRefresh';

// These handle their own drags, or scroll inside the page.
const ownDrag = '.leaflet-container, input, select, textarea';

function startsInsideScrolledBox(target: EventTarget | null) {
    if (!(target instanceof Element) || target.closest(ownDrag)) {
        return true;
    }

    for (let element: Element | null = target; element && element !== document.body; element = element.parentElement) {
        if (element.scrollTop > 0) {
            return true;
        }
    }

    return false;
}

export interface PullState {
    distance: number;
    refreshing: boolean;
}

/**
 * The app's pull to refresh: a drag down from the top of the page past the threshold calls
 * <paramref name="onRefresh"/>. It never uses the WebView's own reload, which would restart the app. The page
 * loads again through the app's caches, so readings are at most a minute old while forecasts keep their copy.
 */
export function usePullRefresh(enabled: boolean, onRefresh: () => void): PullState {
    const [state, setState] = useState<PullState>({ distance: 0, refreshing: false });
    const start = useRef<{ x: number; y: number }>(null);
    const refresh = useRef(onRefresh);

    useEffect(() => {
        refresh.current = onRefresh;
    });

    useEffect(() => {
        if (!enabled) {
            return;
        }

        let timer: number | undefined;

        function handleStart(event: TouchEvent) {
            const touch = event.touches[0];
            start.current = event.touches.length === 1 && window.scrollY <= 0 && !startsInsideScrolledBox(event.target)
                ? { x: touch.clientX, y: touch.clientY }
                : null;
        }

        function handleMove(event: TouchEvent) {
            if (!start.current) {
                return;
            }

            const touch = event.touches[0];
            const distance = window.scrollY <= 0 ? pullDistance(touch.clientX - start.current.x, touch.clientY - start.current.y) : 0;
            setState(current => current.distance === distance ? current : { ...current, distance });
        }

        function handleEnd(event: TouchEvent) {
            if (!start.current) {
                return;
            }

            const touch = event.changedTouches[0];
            const ready = pullReady(pullDistance(touch.clientX - start.current.x, touch.clientY - start.current.y)) && window.scrollY <= 0;
            start.current = null;
            setState({ distance: 0, refreshing: ready });
            if (ready) {
                refresh.current();
                window.clearTimeout(timer);

                // Long enough to see; the page's own loading text shows the rest.
                timer = window.setTimeout(() => setState({ distance: 0, refreshing: false }), 800);
            }
        }

        function handleCancel() {
            start.current = null;
            setState(current => ({ ...current, distance: 0 }));
        }

        document.addEventListener('touchstart', handleStart, { passive: true });
        document.addEventListener('touchmove', handleMove, { passive: true });
        document.addEventListener('touchend', handleEnd);
        document.addEventListener('touchcancel', handleCancel);
        return () => {
            // Leaving a page mid-refresh cancels the timer that would hide "Refreshing…", so hide it now.
            window.clearTimeout(timer);
            start.current = null;
            setState({ distance: 0, refreshing: false });
            document.removeEventListener('touchstart', handleStart);
            document.removeEventListener('touchmove', handleMove);
            document.removeEventListener('touchend', handleEnd);
            document.removeEventListener('touchcancel', handleCancel);
        };
    }, [enabled]);

    return state;
}
