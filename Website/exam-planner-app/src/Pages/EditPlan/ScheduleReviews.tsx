import { createContext, useContext, useEffect, useState } from "react";
import type { ReactNode } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";
import { getReviews, saveReview } from "../../api/features/reviews/reviewApi.ts";
import type { Board, Decision, Flag, Review, Submission } from "../../api/features/reviews/reviewApi.ts";
import type { Schedule, SessionTeacher } from "../../api/features/calendar/calendarTypes.ts";

const labels = {
    pending: "Pending",
    approved: "Approved",
    flagged: "Changes requested",
    recheck: "Review again"
};

const kinds = {
    unavailable: "Unavailable",
    preferAvoid: "Prefer to avoid"
};

const Reviews = createContext<Review[] | null>(null);

function Feedback({ row, date }: {
    row: Review;
    date?: string;
}) {
    return (
        <div
            className="cal-room-form"
            style={{ overflowWrap: "anywhere" }}
        >
            <strong>
                {row.name} — {labels[row.status]}
                {!row.canLogin && " (no login)"}
            </strong>

            {row.remarks && (
                <p className="cal-exam-note-text">
                    {row.remarks}
                </p>
            )}

            {row.flags
                .filter(f => date === undefined || f.date === date)
                .map((f, i) => (
                    <div key={i} className="cal-warning">
                        {f.date} · {kinds[f.kind]}
                        {f.note && ` — ${f.note}`}
                    </div>
                ))}
        </div>
    );
}

export function BookingReviews({ date, selected }: {
    date: string;
    selected: SessionTeacher[];
}) {
    const rows = useContext(Reviews);

    if (!selected.length) return null;

    if (!rows) {
        return (
            <p className="cal-warning">
                Teacher availability has not been verified.
            </p>
        );
    }

    return (
        <div className="cal-note-form" aria-live="polite">
            {selected.map(t => {
                const row = rows.find(r => r.teacherId === t.id);

                return row ? (
                    <Feedback
                        key={t.id}
                        row={row}
                        date={date}
                    />
                ) : (
                    <p key={t.id}>
                        {t.name} — no review loaded.
                        Refresh teacher reviews.
                    </p>
                );
            })}
        </div>
    );
}

function Editor({ mine, days, submit }: {
    mine: Review;
    days: string[];
    submit: (
        data: Pick<Submission, "status" | "remarks" | "flags">
    ) => Promise<void>;
}) {
    const [status, setStatus] = useState<Decision>(
        mine.status === "recheck" ? "pending" : mine.status
    );

    const [remarks, setRemarks] = useState(mine.remarks);
    const [flags, setFlags] = useState(mine.flags);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState("");

    const available = days.filter(
        d => !flags.some(f => f.date === d)
    );

    function change(index: number, patch: Partial<Flag>) {
        setFlags(old =>
            old.map((f, i) =>
                i === index ? { ...f, ...patch } : f
            )
        );
    }

    async function save() {
        setBusy(true);
        setError("");

        try {
            await submit({
                status,
                remarks,
                flags
            });
        } catch (e) {
            setError(getErrorMessage(e));
        } finally {
            setBusy(false);
        }
    }

    return (
        <div className="cal-note-form">
            {mine.status === "recheck" && (
                <p className="cal-warning">
                    The timetable or availability changed.
                    Please review again.
                </p>
            )}
            <label className="cal-field">
                My decision
                <select
                    value={status}
                    disabled={busy}
                    onChange={e =>
                        setStatus(e.target.value as Decision)
                    }
                >
                    <option value="pending">
                        Still reviewing
                    </option>
                    <option value="approved">
                        Approve this schedule
                    </option>
                    <option value="flagged">
                        Request changes
                    </option>
                </select>
            </label>
            <label className="cal-field">
                Remarks for the planner
                <textarea
                    rows={3}
                    maxLength={2000}
                    value={remarks}
                    disabled={busy}
                    onChange={e => setRemarks(e.target.value)}
                />
            </label>
            <p className="cal-note">
                Saved remarks are visible to planners even
                while pending. Availability applies to every
                plan on the same dates.
            </p>
            <label className="cal-field">
                Flag a date
                <select
                    value=""
                    disabled={busy || !available.length}
                    onChange={e => {
                        const date = e.target.value;

                        if (date) {
                            setFlags(old => [
                                ...old,
                                {
                                    date,
                                    kind: "unavailable",
                                    note: ""
                                }
                            ]);
                        }
                    }}
                >
                    <option value="">
                        {available.length
                            ? "Choose an exam day"
                            : "No more exam days"}
                    </option>
                    {available.map(d => (
                        <option key={d} value={d}>
                            {d}
                        </option>
                    ))}
                </select>
            </label>
            {flags.map((f, i) => (
                <div className="cal-room-form" key={i}>
                    <label className="cal-field">
                        {f.date}
                        <select
                            disabled={busy}
                            value={f.kind}
                            onChange={e =>
                                change(i, {
                                    kind: e.target.value as Flag["kind"]
                                })
                            }
                        >
                            <option value="unavailable">
                                Unavailable
                            </option>
                            <option value="preferAvoid">
                                Prefer to avoid
                            </option>
                        </select>
                    </label>
                    <label className="cal-field">
                        Date note
                        <input
                            disabled={busy}
                            value={f.note}
                            maxLength={500}
                            onChange={e =>
                                change(i, {
                                    note: e.target.value
                                })
                            }
                        />
                    </label>
                    <button
                        type="button"
                        className="cal-link"
                        disabled={busy}
                        onClick={() =>
                            setFlags(old =>
                                old.filter((_, n) => n !== i)
                            )
                        }
                    >
                        Remove date
                    </button>
                </div>
            ))}
            {error && (
                <p role="alert" className="via-field-error">
                    {error}
                </p>
            )}
            <button
                type="button"
                className="via-button"
                disabled={busy}
                onClick={() => void save()}
            >
                {busy ? "Saving…" : "Save review"}
            </button>
        </div>
    );
}

export function ScheduleReviews({ plan, admin, children }: {
    plan: Schedule | null;
    admin: boolean;
    children: ReactNode;
}) {
    const [board, setBoard] = useState<Board | null>(null);
    const [error, setError] = useState("");
    const [message, setMessage] = useState("");
    const [reload, setReload] = useState(0);

    const id = plan?.id;

    const version = [...(plan?.sessions ?? [])]
        .sort((a, b) => a.id - b.id)
        .map(s => `${s.id}:${s.rowVersion}`)
        .join(",");

    useEffect(() => {
        if (id === undefined) return;

        let cancelled = false;

        getReviews(id)
            .then(data => {
                if (!cancelled) {
                    setBoard(data);
                    setError("");
                }
            })
            .catch(e => {
                if (!cancelled) {
                    setError(getErrorMessage(e));
                }
            });

        return () => {
            cancelled = true;
        };
    }, [id, version, reload]);

    const current =
        board?.version === version && !error
            ? board
            : null;

    const rows = current?.rows ?? [];
    const mine = rows[0];

    const finished = rows.filter(
        r => r.status === "approved" || r.status === "flagged"
    ).length;

    const assigned = new Set(
        plan?.sessions.flatMap(
            s => s.teachers.map(t => t.id)
        )
    );

    return (
        <Reviews.Provider value={admin && current ? rows : null}>
            {plan && (
                <details className="cal-card cal-priority">
                    <summary>
                        <strong>
                            {admin
                                ? "Teacher reviews"
                                : "My schedule review"}
                        </strong>
                        {current && (
                            <span>
                                {admin
                                    ? `${finished} of ${rows.length} finished`
                                    : labels[mine.status]}
                            </span>
                        )}
                    </summary>
                    <div className="cal-priority-body">
                        {(admin || error) && (
                            <button
                                type="button"
                                className="cal-link"
                                onClick={() =>
                                    setReload(n => n + 1)
                                }
                            >
                                Refresh teacher reviews
                            </button>
                        )}
                        {error ? (
                            <p role="alert">{error}</p>
                        ) : !board ? (
                            <p>Loading reviews…</p>
                        ) : !current ? (
                            <p role="alert">
                                Schedule changed.
                                Reload the calendar.
                            </p>
                        ) : admin ? (
                            <div
                                className="cal-note-form"
                                style={{
                                    maxHeight: 360,
                                    overflowY: "auto"
                                }}
                            >
                                {!rows.length && (
                                    <p>No teacher accounts.</p>
                                )}
                                {rows.map((r, i) => (
                                    <div key={i}>
                                        {r.teacherId !== null &&
                                            assigned.has(r.teacherId) && (
                                                <small>
                                                    Assigned to this plan
                                                </small>
                                            )}
                                        <Feedback row={r} />
                                    </div>
                                ))}
                            </div>
                        ) : plan.approved ? (
                            <Feedback row={mine} />
                        ) : (
                            <Editor
                                key={mine.revision}
                                mine={mine}
                                days={current.days}
                                submit={async values => {
                                    setMessage("");
                                    const saved = await saveReview(
                                        plan.id,
                                        {
                                            ...values,
                                            version,
                                            revision: mine.revision
                                        }
                                    );
                                    setBoard(saved);
                                    setMessage("Review saved.");
                                }}
                            />
                        )}
                        {message && (
                            <p role="status">{message}</p>
                        )}
                    </div>
                </details>
            )}
            {children}
        </Reviews.Provider>
    );
}