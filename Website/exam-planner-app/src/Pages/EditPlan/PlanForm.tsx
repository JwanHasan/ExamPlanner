import { useState } from "react";
import type { FormEvent } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";

interface PlanFormProps {
    monthLabel: string;
    defaultName: string;
    onCreate: (name: string) => Promise<void>;
}

const PlanForm = ({ monthLabel, defaultName, onCreate }: PlanFormProps) => {
    const [name, setName] = useState(defaultName);
    const [saving, setSaving] = useState(false);
    const [problem, setProblem] = useState<string | null>(null);

    const submit = async (event: FormEvent) => {
        event.preventDefault();
        if (!name.trim()) return setProblem("Give the exam plan a name.");

        setSaving(true);
        setProblem(null);
        try {
            await onCreate(name.trim());
        } catch (error) {
            setProblem(getErrorMessage(error));
            setSaving(false);
        }
    };

    return (
        <form className="cal-form cal-plan-form" onSubmit={submit} noValidate>
            <p className="via-caption">There is no exam plan for {monthLabel} yet. Create it to start planning exams.</p>
            <label className="cal-field">
                <span>Name of the plan</span>
                <input type="text" value={name} onChange={event => setName(event.target.value)} />
            </label>
            {problem && <p className="via-field-error" role="alert">{problem}</p>}
            <button type="submit" className="via-button" disabled={saving}>
                {saving ? "Creating…" : "Create plan"}
            </button>
        </form>
    );
};

export default PlanForm;
