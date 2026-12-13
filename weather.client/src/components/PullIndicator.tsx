import { pullReady } from '../pullRefresh';
import type { PullState } from '../usePullRefresh';

/** The pill that follows a pull down and says what letting go will do. */
function PullIndicator({ distance, refreshing }: PullState) {
    if (distance === 0 && !refreshing) {
        return null;
    }

    const text = refreshing ? 'Refreshing…' : pullReady(distance) ? 'Release to refresh' : 'Pull to refresh';
    return (
        <div className="pull-indicator" style={{ transform: `translate(-50%, ${refreshing ? 56 : distance}px)` }} role={refreshing ? 'status' : undefined}>
            {text}
        </div>
    );
}

export default PullIndicator;
