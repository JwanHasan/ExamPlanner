import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { EXAM_MONTHS, stepExamMonth, upcomingExamMonth } from "../../api/features/calendar/calendarUtils";
import { useMyExams } from "../../api/features/myExams/useMyExams.ts";
import { examsInMonth, monthsWithExams, nextExamMonth, planOfMonth } from "../../api/features/myExams/myExamsUtils.ts";
import type { ExamMonthPosition } from "../../api/features/myExams/myExamsTypes";
import TopBar from "../Shared/TopBar.tsx";
import CalendarGrid from "../EditPlan/CalendarGrid.tsx";
import MyExamsPanel from "./MyExamsPanel.tsx";
import "../Themes/MitVia.css";
import "../Themes/EditPlan.css";
import "../Themes/MyExams.css";

const NO_OVERLAPS = new Map<string, number>();

const MyExamsPage = () => {
    const navigate = useNavigate();
    const { exams, loading, error } = useMyExams();

    const [today] = useState(() => new Date());
    const [chosen, setChosen] = useState<ExamMonthPosition | null>(null);
    const [selectedDate, setSelectedDate] = useState<string | null>(null);

    const shown = chosen ?? nextExamMonth(exams, today) ?? upcomingExamMonth(today);
    const { name: monthName, index: month } = EXAM_MONTHS[shown.position];
    const monthExams = examsInMonth(exams, shown.year, month);
    const plan = planOfMonth(exams, shown.year, month);

    const showMonth = (next: ExamMonthPosition) => {
        setChosen({ year: next.year, position: next.position });
        setSelectedDate(null);
    };

    return (
        <div className="via-page">
            {/* Top bar */}
            <TopBar />

            {/* Title bar */}
            <div className="via-titlebar">
                <h1>My exams</h1>
                <div className="cal-month-nav">
                    <button type="button" aria-label="Previous exam month" onClick={() => showMonth(stepExamMonth(shown.year, shown.position, -1))}>‹</button>
                    <span aria-live="polite">{monthName} {shown.year}</span>
                    <button type="button" aria-label="Next exam month" onClick={() => showMonth(stepExamMonth(shown.year, shown.position, 1))}>›</button>
                </div>
            </div>

            <main className="via-content">
                <div className="cal-layout">
                    {/* Calendar */}
                    <section className="cal-card" aria-label={`My exams in ${monthName} ${shown.year}`}>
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
                                    <span className="cal-plan-empty">{loading ? "Loading your exams…" : "No exams this month"}</span>
                                )}
                            </div>
                            <ul className="cal-legend">
                                <li>Exam</li>
                                <li className="weekend">Weekend</li>
                            </ul>
                        </div>

                        <CalendarGrid
                            year={shown.year}
                            month={month}
                            exams={monthExams}
                            overlapCounts={NO_OVERLAPS}
                            selectedDate={selectedDate}
                            canSelect={!loading && !error}
                            onSelect={setSelectedDate}
                        />
                    </section>

                    {/* Side panel */}
                    <MyExamsPanel
                        year={shown.year}
                        monthName={monthName}
                        exams={monthExams}
                        plan={plan}
                        months={monthsWithExams(exams)}
                        selectedDate={selectedDate}
                        loading={loading}
                        error={error}
                        onSelectDate={setSelectedDate}
                        onShowMonth={showMonth}
                    />
                </div>

                {/* Buttons */}
                <footer className="via-actions">
                    <button type="button" className="via-button-secondary" onClick={() => navigate("/my-courses")}>
                        My courses
                    </button>
                </footer>
            </main>
        </div>
    );
};

export default MyExamsPage;
