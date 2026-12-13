import { Component, type ReactNode } from 'react';

interface Props {
    message: string;
    children: ReactNode;
}

interface State {
    failed: boolean;
}

// A lazy page can fail to load, for example in a tab left open across a new release.
class ErrorBoundary extends Component<Props, State> {
    state: State = { failed: false };

    static getDerivedStateFromError(): State {
        return { failed: true };
    }

    render() {
        // The app serves only its start page, so reloading a page such as /radar there would fail. The site's build
        // drops the app's branch.
        const reload = () => import.meta.env.MODE === 'app' ? window.location.replace('/') : window.location.reload();

        if (!this.state.failed) {
            return this.props.children;
        }

        return (
            <main>
                <p className="error" role="alert">{this.props.message}</p>
                <button type="button" onClick={reload}>Reload</button>
            </main>
        );
    }
}

export default ErrorBoundary;
