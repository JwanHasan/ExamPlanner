import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useAuth } from "../../api/features/auth/useAuth.ts";
import { homePathFor, isAdmin } from "../../api/features/auth/roles.ts";
import { useExams } from "../../api/features/exams/useExams.ts";
import { useRooms } from "../../api/features/rooms/useRooms.ts";
import { useTeachers } from "../../api/features/teachers/useTeachers.ts";
import { useOverlaps } from "../../api/features/overlaps/useOverlaps.ts";
import { usePriorities } from "../../api/features/priority/usePriorities.ts";
import { countByDate } from "../../api/features/overlaps/overlapUtils.ts";
import { useExamPlan } from "../../api/features/calendar/useExamPlan";
import { EXAM_MONTHS, stepExamMonth, upcomingExamMonth } from "../../api/features/calendar/calendarUtils";
import type { ExamInput } from "../../api/features/calendar/calendarTypes";
import TopBar from "../Shared/TopBar.tsx";
import CalendarGrid from "./CalendarGrid.tsx";
import ExamPanel from "./ExamPanel.tsx";
import PriorityPanel from "./PriorityPanel.tsx";
import "../Themes/MitVia.css";
import "../Themes/EditPlan.css";

const EditPlan = () => {
    const navigate = useNavigate();
    const { user } = useAuth();
    const admin = isAdmin(user);
    const examOptions = useExams();
    const rooms = useRooms();

    const [start] = useState(() => upcomingExamMonth(new Date()));
    const [year, setYear] = useState(start.year);
    const [position, setPosition] = useState(start.position);
    const [selectedDate, setSelectedDate] = useState<string | null>(null);

    const { name: monthName, index: month } = EXAM_MONTHS[position];
    const examPlan = useExamPlan(year, month);
    const { plan } = examPlan;
    const teachers = useTeachers(admin);
    // Overlap flags are for planners. They are fetched again whenever an exam changes.
    const { overlaps, error: overlapError } = useOverlaps(
        admin && plan ? plan.id : null,
        examPlan.exams.map(exam => `${exam.id}:${exam.rowVersion}`).join());

    // The PO's priority order. Only for planners, and fetched again whenever an exam changes (planned or not).
    const priorities = usePriorities(admin, examPlan.exams.map(exam => `${exam.planningElementId}:${exam.rowVersion}`).join());

    const step = (by: number) => {
        const next = stepExamMonth(year, position, by);
        setYear(next.year);
        setPosition(next.position);
        setSelectedDate(null);
    };

    const saveExam = async (exam: ExamInput) => {
        const saved = await examPlan.saveExam(exam);
        setSelectedDate(saved.date);
    };

    return (
        <div className="via-page">
            {/* Top bar */}
            <TopBar />

            {/* Title bar */}
            <div className="via-titlebar">
                <h1>{admin ? "Edit exam plan" : "Exam plan"}</h1>
                <div className="cal-month-nav">
                    <button type="button" aria-label="Previous exam month" onClick={() => step(-1)}>‹</button>
                    <span aria-live="polite">{monthName} {year}</span>
                    <button type="button" aria-label="Next exam month" onClick={() => step(1)}>›</button>
                </div>
            </div>

            <main className="via-content">
                {admin && <PriorityPanel priorities={priorities} />}

                <div className="cal-layout">
                    {/* Calendar */}
                    <section className="cal-card" aria-label={`Calendar for ${monthName} ${year}`}>
                        <div className="cal-toolbar">
                            <div className="cal-plan">
                                {plan ? (
                                    <>
                                        <strong>{plan.name}</strong>
                                        <span className={`cal-badge${plan.approved ? " approved" : ""}`}>
                                            {plan.approved ? "Approved" : "Draft"}
                                        </span>
                                    </>
                                ) : (
                                    <span className="cal-plan-empty">
                                        {examPlan.loading ? "Loading the exam plan…" : "No exam plan for this month yet"}
                                    </span>
                                )}
                            </div>
                            <ul className="cal-legend">
                                <li>Exam</li>
                                <li className="weekend">Weekend</li>
                                {admin && <li className="overlap">Overlap</li>}
                            </ul>
                        </div>

                        <CalendarGrid
                            year={year}
                            month={month}
                            exams={examPlan.exams}
                            overlapCounts={countByDate(overlaps)}
                            selectedDate={selectedDate}
                            canSelect={plan !== null}
                            onSelect={setSelectedDate}
                        />
                    </section>

                    {/* Side panel */}
                    <ExamPanel
                        key={selectedDate ?? "month"}
                        year={year}
                        month={month}
                        monthName={monthName}
                        plan={plan}
                        planLoading={examPlan.loading}
                        planError={examPlan.error}
                        exams={examPlan.exams}
                        selectedDate={selectedDate}
                        isAdmin={admin}
                        examOptions={examOptions}
                        priorities={priorities.items}
                        rooms={rooms}
                        teachers={teachers}
                        overlaps={overlaps}
                        overlapError={overlapError}
                        onSelectDate={setSelectedDate}
                        onCreatePlan={examPlan.createPlan}
                        onSave={saveExam}
                        onRemove={examPlan.removeExam}
                        onSaveNote={examPlan.saveNote}
                    />
                </div>

                {/* Buttons */}
                <footer className="via-actions">
                    {admin ? (
                        <button type="button" className="via-button-secondary" onClick={() => navigate("/Main")}>
                            « Main menu
                        </button>
                    ) : (
                        <button type="button" className="via-button-secondary" onClick={() => navigate(homePathFor(user))}>
                            « Courses
                        </button>
                    )}
                </footer>
            </main>
        </div>
    );
};

export default EditPlan;
