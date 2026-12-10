import { useState } from "react";
import { overlapKey, whoOverlaps } from "../../api/features/overlaps/overlapUtils.ts";
import type { Overlap, OverlapSession } from "../../api/features/overlaps/overlapTypes.ts";

const SHOWN = 4;

const time = (session: OverlapSession) =>
    session.startTime && session.endTime ? `${session.startTime.slice(0, 5)}–${session.endTime.slice(0, 5)}` : "all day";

// Each overlap is one closed line; opening it shows the exams and everybody involved.
const OverlapList = ({ overlaps }: { overlaps: Overlap[] }) => {
    const [showAll, setShowAll] = useState(false);
    const shown = showAll ? overlaps : overlaps.slice(0, SHOWN);

    return (
        <div className="cal-overlaps">
            {shown.map(overlap => (
                <details key={overlapKey(overlap)} className="cal-overlap">
                    <summary>
                        <span aria-hidden="true">⚠ </span>
                        <strong>{whoOverlaps(overlap)}</strong>: {overlap.sessions.map(session => session.nickname).join(" + ")}
                        {overlap.timesOverlap ? " (same time)" : " (same day)"}
                    </summary>
                    <ul>
                        {overlap.sessions.map(session => (
                            <li key={session.sessionId}>
                                {session.nickname}, {time(session)}{session.campus ? `, ${session.campus}` : ""}
                                {session.sessionId === 0 ? " (this exam)" : ""}
                            </li>
                        ))}
                    </ul>
                    {overlap.teachers.length > 0 && (
                        <p><strong>Teachers:</strong> {overlap.teachers.map(person => person.name).join(", ")}</p>
                    )}
                    {overlap.students.length > 0 && (
                        <p className="cal-overlap-people" tabIndex={0}>
                            <strong>Students:</strong> {overlap.students.map(person => person.name).join(", ")}
                        </p>
                    )}
                    {overlap.uncertain && (
                        <p>One of these exams has several bookings, so some students may belong to another one.</p>
                    )}
                </details>
            ))}
            {overlaps.length > SHOWN && (
                <button type="button" className="cal-link" onClick={() => setShowAll(value => !value)}>
                    {showAll ? "Show fewer" : `Show all ${overlaps.length} overlaps`}
                </button>
            )}
        </div>
    );
};

export default OverlapList;
