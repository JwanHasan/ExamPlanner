import { useState } from "react";
import type { KeyboardEvent } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";
import type { useTeachers } from "../../api/features/teachers/useTeachers.ts";

interface TeacherPickerProps {
    selected: { id: number; name: string }[];
    onChange: (selected: { id: number; name: string }[]) => void;
    teachers: ReturnType<typeof useTeachers>;
}

const TeacherPicker = ({ selected, onChange, teachers }: TeacherPickerProps) => {
    const [adding, setAdding] = useState(false);
    const [name, setName] = useState("");
    const [email, setEmail] = useState("");
    const [saving, setSaving] = useState(false);
    const [problem, setProblem] = useState<string | null>(null);

    const available = teachers.teachers.filter(teacher => !selected.some(item => item.id === teacher.id));

    const choose = (id: number) => {
        const teacher = teachers.teachers.find(item => item.id === id);
        if (teacher) onChange([...selected, { id: teacher.id, name: teacher.name }]);
    };

    const save = async () => {
        if (!name.trim() || !email.trim()) return setProblem("Give the teacher a name and an email address.");

        setSaving(true);
        setProblem(null);
        try {
            const teacher = await teachers.addTeacher(name.trim(), email.trim());
            onChange([...selected, { id: teacher.id, name: teacher.name }]);
            setAdding(false);
            setName("");
            setEmail("");
        } catch (error) {
            setProblem(getErrorMessage(error));
        } finally {
            setSaving(false);
        }
    };

    // Enter saves the teacher instead of submitting the whole exam form.
    const saveOnEnter = (event: KeyboardEvent<HTMLDivElement>) => {
        if (event.key !== "Enter") return;
        event.preventDefault();
        void save();
    };

    return (
        <>
            <label className="cal-field">
                <span>Teachers <em className="cal-optional">(optional)</em></span>
                <select value="" onChange={event => choose(Number(event.target.value))}>
                    <option value="">{teachers.teachers.length === 0 ? "No teachers yet" : "Add a teacher"}</option>
                    {available.map(teacher => (
                        <option key={teacher.id} value={teacher.id}>{teacher.name} ({teacher.email})</option>
                    ))}
                </select>
            </label>
            {selected.length > 0 && (
                <ul className="cal-chips" aria-label="Teachers of this exam">
                    {selected.map(teacher => (
                        <li key={teacher.id}>
                            {teacher.name}
                            <button
                                type="button"
                                className="cal-remove"
                                aria-label={`Remove ${teacher.name}`}
                                onClick={() => onChange(selected.filter(item => item.id !== teacher.id))}
                            >
                                ×
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {teachers.error && <p className="via-field-error" role="alert">The teachers could not be loaded: {teachers.error}</p>}

            {adding ? (
                <div className="cal-room-form" role="group" aria-label="New teacher" onKeyDown={saveOnEnter}>
                    <label className="cal-field">
                        <span>Teacher name</span>
                        <input type="text" value={name} onChange={event => setName(event.target.value)} />
                    </label>
                    <label className="cal-field">
                        <span>Email</span>
                        <input type="email" value={email} onChange={event => setEmail(event.target.value)} />
                    </label>
                    {problem && <p className="via-field-error" role="alert">{problem}</p>}
                    <div className="cal-room-actions">
                        <button type="button" className="via-button-secondary via-button-small" onClick={() => setAdding(false)} disabled={saving}>
                            Cancel
                        </button>
                        <button type="button" className="via-button via-button-small" onClick={() => void save()} disabled={saving}>
                            {saving ? "Saving…" : "Save teacher"}
                        </button>
                    </div>
                </div>
            ) : (
                <button type="button" className="cal-link" onClick={() => setAdding(true)}>
                    Add a new teacher
                </button>
            )}
        </>
    );
};

export default TeacherPicker;
