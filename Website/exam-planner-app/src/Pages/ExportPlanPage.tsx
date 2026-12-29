import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { getSchedules } from "../api/features/calendar/scheduleApi.ts";
import type { ScheduleSummary } from "../api/features/calendar/calendarTypes.ts";
import { formatLongDate } from "../api/features/calendar/calendarUtils.ts";
import { getErrorMessage } from "../api/errorHandler.ts";
import TopBar from "./Shared/TopBar.tsx";
import ExportPlanButton from "./Shared/ExportPlanButton.tsx";
import "./Themes/MitVia.css";
import "./Themes/ExportPlan.css";

const ExportPlanPage = () => {
    const navigate = useNavigate();
    const [plans, setPlans] = useState<ScheduleSummary[] | null>(null);
    const [error, setError] = useState<string | null>(null);

    useEffect(() => {
        let cancelled = false;

        getSchedules()
            .then(result => {
                if (!cancelled) setPlans([...result].sort((a, b) => b.id - a.id));
            })
            .catch(err => {
                if (!cancelled) setError(getErrorMessage(err));
            });

        return () => {
            cancelled = true;
        };
    }, []);

    return (
        <div className="via-page">
            <TopBar />
            <div className="via-titlebar">
                <h1>Export exam plan</h1>
            </div>
            <main className="via-content">
                <p>
                    The file has the layout of the Krydsark. January and February are exported together, and so are
                    June and August. Students are only counted, teachers are shown with their initials, and notes are left out.
                </p>
                {error ? (
                    <p role="alert" className="export-error">{error}</p>
                ) : !plans ? (
                    <p>Loading the exam plans…</p>
                ) : plans.length === 0 ? (
                    <p>There is no exam plan yet.</p>
                ) : (
                    <ul className="export-list">
                        {plans.map(plan => (
                            <li key={plan.id}>
                                <div className="export-plan">
                                    <strong>{plan.name}</strong>
                                    <span>
                                        {plan.approved ? "Approved" : "Draft"}
                                        {plan.firstDay && plan.lastDay &&
                                            ` · ${formatLongDate(plan.firstDay)} – ${formatLongDate(plan.lastDay)}`}
                                    </span>
                                </div>
                                <ExportPlanButton planId={plan.id} planName={plan.name} />
                            </li>
                        ))}
                    </ul>
                )}
                <footer className="via-actions">
                    <button type="button" className="via-button-secondary" onClick={() => navigate("/Main")}>
                        « Main menu
                    </button>
                </footer>
            </main>
        </div>
    );
};

export default ExportPlanPage;
