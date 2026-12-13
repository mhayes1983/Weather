import type { ReactNode } from 'react';

interface AboutNoteProps {
    /** What the closed note says, such as "About these totals". */
    summary: string;
    children: ReactNode;
}

/** A table's explanation, closed at first so it doesn't push the table down the page. */
function AboutNote({ summary, children }: AboutNoteProps) {
    return (
        <details className="about-note">
            <summary>{summary}</summary>
            <p className="table-note">{children}</p>
        </details>
    );
}

export default AboutNote;
