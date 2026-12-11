import { examDetails, formatLongDate, formatShortDate } from "../../api/features/calendar/calendarUtils";
import type { PlannedExam } from "../../api/features/calendar/calendarTypes";
import type { MonthPlan, MonthWithExams } from "../../api/features/myExams/myExamsTypes";

interface MyExamsPanelProps {
    year: number;
    monthName: string;
    exams: PlannedExam[];
    plan: MonthPlan | null;
    months: MonthWithExams[];
    selectedDate: string | null;
    loading: boolean;
    error: string | null;
    onSelectDate: (date: string | null) => void;
    onShowMonth: (month: MonthWithExams) => void;
}

const MyExamsPanel = (props: MyExamsPanelProps) => {
    const { year, monthName, exams, plan, months, selectedDate, loading, error, onSelectDate, onShowMonth } = props;

    // ---------- Selected day ----------

    if (selectedDate) {
        const dayExams = exams.filter(exam => exam.date === selectedDate);
        return (
            <aside className="cal-panel" aria-label={formatLongDate(selectedDate)}>
                <button type="button" className="cal-link" onClick={() => onSelectDate(null)}>
                    « {monthName} overview
                </button>
                <h2>{formatLongDate(selectedDate)}</h2>

                {dayExams.length === 0 ? (
                    <p className="via-caption">You have no exams on this day.</p>
                ) : (
                    <ul className="cal-day-list">
                        {dayExams.map(exam => (
                            <li key={exam.id}>
                                <div className="cal-exam-text">
                                    <strong>{exam.nickname}</strong>
                                    {exam.courseName && <span>{exam.courseName}</span>}
                                    <span>{examDetails(exam)}</span>
                                </div>
                            </li>
                        ))}
                    </ul>
                )}
            </aside>
        );
    }

    // ---------- Month overview ----------

    const otherMonths = months.filter(month => month.label !== `${monthName} ${year}`);

    return (
        <aside className="cal-panel" aria-label="My exams this month">
            <h2>{monthName} {year}</h2>

            {error && <p className="via-field-error" role="alert">Your exams could not be loaded: {error}</p>}
            {loading && <p className="via-caption">Loading your exams…</p>}

            {!loading && !error && exams.length === 0 && (
                <p className="via-caption">
                    {months.length === 0 ? "You have no exams planned yet." : `You have no exams in ${monthName} ${year}.`}
                </p>
            )}

            {exams.length > 0 && (
                <>
                    <p className="via-caption">
                        {`${exams.length} exam${exams.length === 1 ? "" : "s"} this month.`} Choose a day to see its details.
                    </p>
                    {plan && !plan.approved && (
                        <p className="cal-note cal-readonly">This exam plan is still a draft, so dates, times and rooms can change.</p>
                    )}
                    <ul className="cal-agenda">
                        {exams.map(exam => (
                            <li key={exam.id}>
                                <button type="button" onClick={() => onSelectDate(exam.date)}>
                                    <span className="cal-agenda-date">{formatShortDate(exam.date)}</span>
                                    <span className="cal-exam">{exam.nickname}</span>
                                    <span className="cal-agenda-info" title={examDetails(exam)}>{examDetails(exam)}</span>
                                </button>
                            </li>
                        ))}
                    </ul>
                </>
            )}

            {!loading && otherMonths.length > 0 && (
                <section aria-label="Other months with exams">
                    <h3>Your other exam months</h3>
                    <ul className="my-exam-months">
                        {otherMonths.map(month => (
                            <li key={month.label}>
                                <button type="button" className="cal-link" onClick={() => onShowMonth(month)}>
                                    {month.label}: {month.count} exam{month.count === 1 ? "" : "s"}
                                </button>
                            </li>
                        ))}
                    </ul>
                </section>
            )}
        </aside>
    );
};

export default MyExamsPanel;
