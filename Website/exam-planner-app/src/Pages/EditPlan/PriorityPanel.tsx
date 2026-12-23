import { useState } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";
import { FACT_FIELDS, groupByTier, hasUnsetDetails, tierName } from "../../api/features/priority/priorityUtils.ts";
import type { ExamPriority, PriorityFacts } from "../../api/features/priority/priorityTypes.ts";
import type { usePriorities } from "../../api/features/priority/usePriorities.ts";

const toValue = (fact: boolean | null) => (fact === null ? "" : fact ? "yes" : "no");
const fromValue = (value: string) => (value === "" ? null : value === "yes");

// The exams in the order the PO plans them. A guide only: nothing here stops the planner from planning
// any exam at any time.
const PriorityPanel = ({ priorities }: { priorities: ReturnType<typeof usePriorities> }) => {
    const { items, loading, error, saveFacts } = priorities;
    const [campus, setCampus] = useState("");
    const [showPlanned, setShowPlanned] = useState(false);
    const [openId, setOpenId] = useState<string | null>(null);
    const [savingId, setSavingId] = useState<string | null>(null);
    const [problem, setProblem] = useState<string | null>(null);

    const campuses = [...new Set(items.map(item => item.city))].sort();
    const inCampus = campus ? items.filter(item => item.city === campus) : items;
    const waiting = inCampus.filter(item => !item.planned);
    const groups = groupByTier(showPlanned ? inCampus : waiting);

    const change = async (exam: ExamPriority, key: keyof PriorityFacts, value: string) => {
        setSavingId(exam.planningElementId);
        setProblem(null);
        try {
            await saveFacts(exam.planningElementId, { ...exam.facts, [key]: fromValue(value) });
        } catch (err) {
            setProblem(getErrorMessage(err));
        } finally {
            setSavingId(null);
        }
    };

    return (
        <details className="cal-card cal-priority">
            <summary>
                <strong>Priority order</strong>
                <span className="cal-priority-count">
                    {loading ? "Loading…" : `${waiting.length} of ${inCampus.length} exams not planned yet`}
                </span>
            </summary>

            <div className="cal-priority-body">
                <p className="cal-note">
                    The order the exam planners usually plan in. It is a guide only: you can plan any exam at any time.
                </p>

                <div className="cal-priority-controls">
                    <label>
                        Campus{" "}
                        <select value={campus} onChange={event => setCampus(event.target.value)}>
                            <option value="">All campuses</option>
                            {campuses.map(name => <option key={name} value={name}>{name}</option>)}
                        </select>
                    </label>
                    <label>
                        <input type="checkbox" checked={showPlanned} onChange={event => setShowPlanned(event.target.checked)} />
                        {" "}Show planned exams too
                    </label>
                </div>

                {error && <p className="via-field-error" role="alert">The priority order could not be loaded: {error}</p>}
                {problem && <p className="via-field-error" role="alert">{problem}</p>}
                {!loading && !error && groups.length === 0 && (
                    <p className="cal-note">{inCampus.length === 0 ? "No exams yet. Import the planning elements first." : "Every exam is planned."}</p>
                )}

                {groups.map(group => (
                    <section key={group.tier} className="cal-priority-group">
                        <h3>
                            <span className="cal-tier">{group.tier}</span> {tierName(group.tier)}
                            <span className="cal-priority-count">{group.exams.length}</span>
                        </h3>
                        <ul>
                            {group.exams.map(exam => {
                                const open = openId === exam.planningElementId;
                                const busy = savingId === exam.planningElementId;
                                return (
                                    <li key={exam.planningElementId} className={exam.planned ? "planned" : ""}>
                                        <div className="cal-priority-line">
                                            <span>
                                                <strong>{exam.nickname}</strong> {exam.courseName}
                                            </span>
                                            <button
                                                type="button"
                                                className="cal-link"
                                                aria-expanded={open}
                                                onClick={() => setOpenId(open ? null : exam.planningElementId)}
                                            >
                                                {open ? "Close" : "Details"}
                                            </button>
                                        </div>
                                        <p className="cal-priority-meta">
                                            {[
                                                exam.city,
                                                `${exam.studentCount} student${exam.studentCount === 1 ? "" : "s"}`,
                                                exam.clashCount > 0
                                                    ? `shares students or teachers with ${exam.clashCount} other exam${exam.clashCount === 1 ? "" : "s"}`
                                                    : null,
                                                exam.planned ? "planned" : null,
                                                exam.tier === 9 && hasUnsetDetails(exam) ? "details not set" : null
                                            ].filter(Boolean).join(" · ")}
                                        </p>

                                        {open && (
                                            <fieldset className="cal-priority-facts" disabled={busy}>
                                                <legend>Details that decide the order</legend>
                                                {FACT_FIELDS.map(field => (
                                                    <label key={field.key} className="cal-field">
                                                        <span>{field.label}</span>
                                                        <select
                                                            value={toValue(exam.facts[field.key])}
                                                            onChange={event => void change(exam, field.key, event.target.value)}
                                                        >
                                                            <option value="">Not set</option>
                                                            <option value="yes">Yes</option>
                                                            <option value="no">No</option>
                                                        </select>
                                                    </label>
                                                ))}
                                                {exam.notes.filter(note => !note.endsWith("not confirmed.")).map(note => (
                                                    <p key={note} className="cal-priority-meta">{note}</p>
                                                ))}
                                            </fieldset>
                                        )}
                                    </li>
                                );
                            })}
                        </ul>
                    </section>
                ))}
            </div>
        </details>
    );
};

export default PriorityPanel;
