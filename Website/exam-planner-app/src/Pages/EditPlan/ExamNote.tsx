import { useState } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";
import type { PlannedExam } from "../../api/features/calendar/calendarTypes";

const MAX_NOTE_LENGTH = 2000;

interface ExamNoteProps {
    exam: PlannedExam;
    onSave: (exam: PlannedExam, note: string) => Promise<void>;
}

const ExamNote = ({ exam, onSave }: ExamNoteProps) => {
    const [editing, setEditing] = useState(false);
    const [draft, setDraft] = useState(exam.note);
    const [saving, setSaving] = useState(false);
    const [problem, setProblem] = useState<string | null>(null);

    const startEditing = () => {
        setDraft(exam.note);
        setProblem(null);
        setEditing(true);
    };

    const store = async (note: string) => {
        setSaving(true);
        setProblem(null);
        try {
            await onSave(exam, note);
            setEditing(false);
        } catch (error) {
            setProblem(getErrorMessage(error));
        } finally {
            setSaving(false);
        }
    };

    // ---------- Note ----------

    if (!editing) {
        return (
            <div className="cal-exam-note">
                {exam.note && <p className="cal-exam-note-text">{exam.note}</p>}
                <button type="button" className="cal-link" onClick={startEditing}>
                    {exam.note ? "Edit note" : "Add note"}
                </button>
            </div>
        );
    }

    // ---------- Editor ----------

    return (
        <div className="cal-note-form">
            <textarea
                aria-label={`Note on ${exam.nickname}`}
                rows={3}
                maxLength={MAX_NOTE_LENGTH}
                value={draft}
                disabled={saving}
                onChange={event => setDraft(event.target.value)}
            />
            <p className="cal-note-hint">Teachers and planners see this note on every session of {exam.nickname}.</p>
            {problem && <p className="via-field-error" role="alert">{problem}</p>}
            <div className="cal-room-actions">
                <button type="button" className="via-button-secondary via-button-small" disabled={saving} onClick={() => setEditing(false)}>
                    Cancel
                </button>
                {exam.note && (
                    <button type="button" className="via-button-secondary via-button-small" disabled={saving} onClick={() => void store("")}>
                        Delete note
                    </button>
                )}
                <button
                    type="button"
                    className="via-button via-button-small"
                    disabled={saving || !draft.trim() || draft.trim() === exam.note}
                    onClick={() => void store(draft.trim())}
                >
                    {saving ? "Saving…" : "Save note"}
                </button>
            </div>
        </div>
    );
};

export default ExamNote;
