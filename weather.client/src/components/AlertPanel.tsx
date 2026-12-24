import type { WeatherAlert } from '../api/alerts';
import { alertTime } from '../localTime';

interface AlertPanelProps {
    alert: WeatherAlert;
    defaultOpen?: boolean;
}

function AlertPanel({ alert, defaultOpen = false }: AlertPanelProps) {
    return (
        <details className={`alert-panel alert-${alert.severity.toLowerCase()}`} open={defaultOpen}>
            <summary>
                <strong>{alert.event}</strong>
                {alert.ends && <span className="alert-until"> until {alertTime(alert.ends)}</span>}
            </summary>
            <div className="alert-body">
                {alert.headline && <p>{alert.headline}</p>}
                {alert.starts && <p>Starts {alertTime(alert.starts)}</p>}
                {alert.description && <p className="alert-text">{alert.description}</p>}
                {alert.instruction && <p className="alert-text"><strong>What to do:</strong> {alert.instruction}</p>}
            </div>
        </details>
    );
}

export default AlertPanel;
