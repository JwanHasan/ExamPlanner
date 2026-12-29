import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useAuth } from "../../api/features/auth/useAuth.ts";
import {
    homePathFor,
    isAdmin
} from "../../api/features/auth/roles.ts";
import { useExams } from "../../api/features/exams/useExams.ts";
import { useRooms } from "../../api/features/rooms/useRooms.ts";
import { useTeachers } from "../../api/features/teachers/useTeachers.ts";
import { useOverlaps } from "../../api/features/overlaps/useOverlaps.ts";
import { usePriorities } from "../../api/features/priority/usePriorities.ts";
import { countByDate } from "../../api/features/overlaps/overlapUtils.ts";
import { useExamPlan } from "../../api/features/calendar/useExamPlan";
import {
    EXAM_MONTHS,
    stepExamMonth,
    upcomingExamMonth
} from "../../api/features/calendar/calendarUtils";
import type { ExamInput } from "../../api/features/calendar/calendarTypes";
import TopBar from "../Shared/TopBar.tsx";
import ExportPlanButton from "../Shared/ExportPlanButton.tsx";
import CalendarGrid from "./CalendarGrid.tsx";
import ExamPanel from "./ExamPanel.tsx";
import PriorityPanel from "./PriorityPanel.tsx";
import { ScheduleReviews } from "./ScheduleReviews.tsx";
import "../Themes/MitVia.css";
import "../Themes/EditPlan.css";
import "../Themes/ExportPlan.css";

export default function EditPlan() {
    const navigate = useNavigate();
    const { user } = useAuth();

    const admin = isAdmin(user);
    const examOptions = useExams();
    const rooms = useRooms();
    const teachers = useTeachers(admin);

    const [{ year, position }, setMonth] = useState(
        () => upcomingExamMonth(new Date())
    );

    const [selectedDate, setSelectedDate] =
        useState<string | null>(null);

    const {
        name: monthName,
        index: month
    } = EXAM_MONTHS[position];

    const calendar = useExamPlan(year, month);

    const { plan, exams } = calendar;

    const { overlaps, error } = useOverlaps(
        admin && plan ? plan.id : null,
        exams.map(e => `${e.id}:${e.rowVersion}`).join()
    );

    const priorities = usePriorities(
        admin,
        exams.map(
            e => `${e.planningElementId}:${e.rowVersion}`
        ).join()
    );

    function step(by: number) {
        setMonth(stepExamMonth(year, position, by));
        setSelectedDate(null);
    }

    async function save(input: ExamInput) {
        const saved = await calendar.saveExam(input);
        setSelectedDate(saved.date);
    }

    return (
        <div className="via-page">
            <TopBar />
            <div className="via-titlebar">
                <h1>
                    {admin ? "Edit exam plan" : "Exam plan"}
                </h1>
                <div className="cal-month-nav">
                    <button
                        type="button"
                        aria-label="Previous exam month"
                        onClick={() => step(-1)}
                    >
                        ‹
                    </button>
                    <span aria-live="polite">
                        {monthName} {year}
                    </span>
                    <button
                        type="button"
                        aria-label="Next exam month"
                        onClick={() => step(1)}
                    >
                        ›
                    </button>
                </div>
            </div>
            <main className="via-content">
                {admin && (
                    <PriorityPanel priorities={priorities} />
                )}
                <ScheduleReviews
                    key={`${plan?.id}:${user?.email}:${admin}`}
                    plan={plan}
                    admin={admin}
                >
                    <div className="cal-layout">
                        <section
                            className="cal-card"
                            aria-label={`Calendar for ${monthName} ${year}`}
                        >
                            <div className="cal-toolbar">
                                <div className="cal-plan">
                                    {plan ? (
                                        <>
                                            <strong>
                                                {plan.name}
                                            </strong>
                                            <span
                                                className={
                                                    plan.approved
                                                        ? "cal-badge approved"
                                                        : "cal-badge"
                                                }
                                            >
                                                {plan.approved
                                                    ? "Approved"
                                                    : "Draft"}
                                            </span>
                                            {admin && (
                                                <ExportPlanButton
                                                    key={plan.id}
                                                    planId={plan.id}
                                                    planName={plan.name}
                                                />
                                            )}
                                        </>
                                    ) : (
                                        <span className="cal-plan-empty">
                                            {calendar.loading
                                                ? "Loading the exam plan…"
                                                : "No exam plan for this month yet"}
                                        </span>
                                    )}
                                </div>
                                <ul className="cal-legend">
                                    <li>Exam</li>
                                    <li className="weekend">
                                        Weekend
                                    </li>
                                    {admin && (
                                        <li className="overlap">
                                            Overlap
                                        </li>
                                    )}
                                </ul>
                            </div>
                            <CalendarGrid
                                year={year}
                                month={month}
                                exams={exams}
                                overlapCounts={countByDate(overlaps)}
                                selectedDate={selectedDate}
                                canSelect={!!plan}
                                onSelect={setSelectedDate}
                            />
                        </section>
                        <ExamPanel
                            key={selectedDate ?? "month"}
                            year={year}
                            month={month}
                            monthName={monthName}
                            plan={plan}
                            planLoading={calendar.loading}
                            planError={calendar.error}
                            exams={exams}
                            selectedDate={selectedDate}
                            isAdmin={admin}
                            examOptions={examOptions}
                            priorities={priorities.items}
                            rooms={rooms}
                            teachers={teachers}
                            overlaps={overlaps}
                            overlapError={error}
                            onSelectDate={setSelectedDate}
                            onCreatePlan={calendar.createPlan}
                            onSave={save}
                            onRemove={calendar.removeExam}
                            onSaveNote={calendar.saveNote}
                        />
                    </div>
                </ScheduleReviews>
                <footer className="via-actions">
                    <button
                        type="button"
                        className="via-button-secondary"
                        onClick={() =>
                            navigate(homePathFor(user))
                        }
                    >
                        {admin ? "« Main menu" : "« Courses"}
                    </button>
                </footer>
            </main>
        </div>
    );
}