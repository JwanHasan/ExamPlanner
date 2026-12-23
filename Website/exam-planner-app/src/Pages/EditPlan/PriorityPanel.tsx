import { useState } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";
import {examLabel, matchesSearch} from "../../api/features/exams/examUtils.ts";
import type {Exam} from "../../api/features/exams/examTypes.ts";
import {preparePriorities, savePriorityFacts} from "../../api/features/priorities/priorityApi.ts";
import type {ExamPriority, PriorityFacts} from "../../api/features/priorities/priorityApi.ts";

const FIELDS: {
    key: keyof PriorityFacts;
    label: string;
}[] = [
    {
        key: "coTaught",
        label: "Shared / co-taught class"
    },
    {
        key: "smallSemester",
        label: "Small semester"
    },
    {
        key: "graduatingStudents",
        label: "Graduating students"
    },
    {
        key: "largeClass",
        label: "Large class"
    }
];

interface PriorityPanelProps {
    scheduleId: number;
    exams: Exam[];
    loading: boolean;
    error: string | null;
    bookingVersion: string;
}

const PriorityPanel = ({scheduleId, exams, loading, error, bookingVersion}: PriorityPanelProps) => {
    const [search, setSearch] = useState("");

    const [selected, setSelected] =
        useState<string[]>([]);

    const [result, setResult] =
        useState<ExamPriority[]>([]);

    const [rankedVersion, setRankedVersion] =
        useState<string | null>(null);

    const [busy, setBusy] =
        useState(false);

    const [message, setMessage] =
        useState<string | null>(null);

    const [problem, setProblem] =
        useState<string | null>(null);

    const shown = exams.filter(
        exam => matchesSearch(exam, search)
    );

    const selectedIds = selected.filter(
        id => exams.some(
            exam => exam.planningElementId === id
        )
    );

    const rankedIds = new Set(
        result.map(
            row => row.priority.planningElementId
        )
    );

    const stale =
        rankedVersion !== bookingVersion ||
        selectedIds.length !== rankedIds.size ||
        selectedIds.some(id => !rankedIds.has(id));

    const toggle = (
        id: string,
        checked: boolean
    ) => {
        setSelected(current =>
            checked
                ? [...new Set([...current, id])]
                : current.filter(item => item !== id)
        );
    };

    const rank = async () => {
        setBusy(true);
        setProblem(null);
        setMessage(null);

        try {
            setResult(
                await preparePriorities(
                    scheduleId,
                    selectedIds
                )
            );

            setRankedVersion(bookingVersion);
        } catch (err) {
            setProblem(getErrorMessage(err));
            setRankedVersion(null);
        } finally {
            setBusy(false);
        }
    };

    const save = async (
        eventId: number,
        facts: PriorityFacts
    ) => {
        setBusy(true);
        setProblem(null);
        setMessage(null);

        try {
            await savePriorityFacts(eventId, facts);

            setMessage("Priority facts saved.");

            //Invalidates the old ranking even if the next request fails.
            setRankedVersion(null);

            setResult(
                await preparePriorities(
                    scheduleId,
                    selectedIds
                )
            );

            setRankedVersion(bookingVersion);
        } catch (err) {
            setProblem(getErrorMessage(err));
        } finally {
            setBusy(false);
        }
    };

    return (
        <details className="cal-card priority-panel">
            <summary>
                <strong>Exam priorities</strong>
            </summary>
            <p className="cal-note">
                Select the exams to rank together for
                this plan, including exams not yet booked.
                Preparing the ranking creates missing
                assessment events, but not bookings.
            </p>
            <label className="cal-field">
                Search exams
                <input
                    type="search"
                    value={search}
                    onChange={
                        event => setSearch(event.target.value)
                    }
                    placeholder="Class, course or campus"
                    disabled={busy || loading}
                />
            </label>
            {loading && (
                <p>Loading exams…</p>
            )}
            {error && (
                <p className="via-field-error" role="alert">
                    {error}
                </p>
            )}
            {!loading && !error && shown.length === 0 && (
                <p>No matching exams.</p>
            )}
            <div className="priority-actions">
                <button
                    type="button"
                    className="via-button-secondary via-button-small"
                    disabled={busy || shown.length === 0}
                    onClick={() =>
                        setSelected(current => [
                            ...new Set([
                                ...current,
                                ...shown.map(
                                    exam => exam.planningElementId
                                )
                            ])
                        ])
                    }
                >
                    Select shown
                </button>
                <button
                    type="button"
                    className="via-button-secondary via-button-small"
                    disabled={busy || selected.length === 0}
                    onClick={() => setSelected([])}
                >
                    Clear selection
                </button>
                <span>
                    {selectedIds.length} selected
                </span>
            </div>
            <div className="priority-candidates">
                {shown.map(exam => (
                    <label key={exam.planningElementId}>
                        <input
                            type="checkbox"
                            checked={selected.includes(
                                exam.planningElementId
                            )}
                            disabled={busy}
                            onChange={event =>
                                toggle(
                                    exam.planningElementId,
                                    event.target.checked
                                )
                            }
                        />
                        {examLabel(exam)} ({exam.city})
                    </label>
                ))}
            </div>
            <button
                type="button"
                className="via-button"
                onClick={() => void rank()}
                disabled={
                    busy ||
                    loading ||
                    !!error ||
                    selectedIds.length === 0
                }
            >
                {
                    busy
                        ? "Working…"
                        : "Prepare and rank selected exams"
                }
            </button>
            {message && (
                <p role="status">{message}</p>
            )}
            {problem && (
                <p className="via-field-error" role="alert">
                    {problem}
                </p>
            )}
            {result.length > 0 && stale && (
                <p className="cal-note">
                    Selection or bookings changed.
                    Rank again to refresh the list.
                </p>
            )}
            {!stale && result.length > 0 && (
                <ol className="priority-results">
                    {result.map(row => (
                        <PriorityRow
                            key={
                                row.priority.eventId +
                                JSON.stringify(row.facts)
                            }
                            row={row}
                            busy={busy}
                            onSave={save}
                        />
                    ))}
                </ol>
            )}
        </details>
    );
};

interface PriorityRowProps {
    row: ExamPriority;
    busy: boolean;

    onSave: (
        eventId: number,
        facts: PriorityFacts
    ) => Promise<void>;
}

const PriorityRow = ({row, busy, onSave}: PriorityRowProps) => {
    const { priority } = row;

    const [facts, setFacts] =
        useState(row.facts);

    const changed = FIELDS.some(
        field =>
            facts[field.key] !== row.facts[field.key]
    );

    return (
        <li>
            <details>
                <summary>
                    <strong>
                        {priority.nickname}
                    </strong>
                    {" — "}Tier {priority.priorityTier}:{" "}
                    {priority.reason}

                    {" · "}{priority.clashCount} related exams
                </summary>

                <p>
                    {priority.courseCode} —{" "}
                    {priority.courseName}
                    {" · "}
                    {priority.studentCount} registered students
                </p>

                {priority.dataWarnings.length > 0 && (
                    <ul>
                        {priority.dataWarnings.map(warning => (
                            <li key={warning}>
                                {warning}
                            </li>
                        ))}
                    </ul>
                )}
                <div className="priority-fields">
                    {FIELDS.map(field => (
                        <label
                            className="cal-field"
                            key={field.key}
                        >
                            {field.label}

                            <select
                                disabled={busy}
                                value={
                                    facts[field.key] === null
                                        ? ""
                                        : String(facts[field.key])
                                }
                                onChange={event => {
                                    const value =
                                        event.target.value;

                                    setFacts(current => ({
                                        ...current,

                                        [field.key]:
                                            value === ""
                                                ? null
                                                : value === "true"
                                    }));
                                }}
                            >
                                <option value="">Unknown</option>
                                <option value="true">Yes</option>
                                <option value="false">No</option>
                            </select>
                        </label>
                    ))}
                </div>
                <button
                    className="via-button-secondary"
                    type="button"
                    disabled={busy || !changed}
                    onClick={() =>
                        void onSave(
                            priority.eventId,
                            facts
                        )
                    }
                >
                    Save facts and re-rank
                </button>
            </details>
        </li>
    );
};
export default PriorityPanel;
