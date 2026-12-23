import { useState } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";
import {examDetails, formatLongDate, formatShortDate, monthBounds, planNameFor} from "../../api/features/calendar/calendarUtils";
import type {ExamInput, PlannedExam, Schedule} from "../../api/features/calendar/calendarTypes";
import type {useExams} from "../../api/features/exams/useExams.ts";
import type {useRooms} from "../../api/features/rooms/useRooms.ts";
import type {useTeachers} from "../../api/features/teachers/useTeachers.ts";
import type {Overlap} from "../../api/features/overlaps/overlapTypes.ts";
import ExamForm from "./ExamForm.tsx";
import ExamNote from "./ExamNote.tsx";
import OverlapList from "./OverlapList.tsx";
import PlanForm from "./PlanForm.tsx";

interface ExamPanelProps {
    year: number;
    month: number;
    monthName: string;
    plan: Schedule | null;
    planLoading: boolean;
    planError: string | null;

    // Full plan for booking and room checks.
    exams: PlannedExam[];
    
    // Filtered plan for displaying exams.
    visibleExams: PlannedExam[];
    selectedDate: string | null;
    isAdmin: boolean;
    examOptions: ReturnType<typeof useExams>;
    priorities: ExamPriority[];
    rooms: ReturnType<typeof useRooms>;
    teachers: ReturnType<typeof useTeachers>;
    overlaps: Overlap[];
    overlapError: string | null;
    onSelectDate: (
        date: string | null
    ) => void;
    onCreatePlan: (
        name: string
    ) => Promise<void>;
    onSave: (
        exam: ExamInput
    ) => Promise<void>;
    onRemove: (
        id: number
    ) => Promise<void>;
    onSaveNote: (
        exam: PlannedExam,
        note: string
    ) => Promise<void>;
}

const ExamPanel = (props: ExamPanelProps) => {
    const {
        year,
        month,
        monthName,
        plan,
        planLoading,
        planError,
        exams,
        visibleExams,
        selectedDate,
        isAdmin,
        examOptions,
        rooms,
        teachers,
        overlaps,
        overlapError,
        onSelectDate,
        onCreatePlan,
        onSave,
        onRemove,
        onSaveNote
    } = props;
    const [editingId, setEditingId] =
        useState<number | null>(null);
    const [savedCount, setSavedCount] =
        useState(0);
    const [removingId, setRemovingId] =
        useState<number | null>(null);
    const [problem, setProblem] =
        useState<string | null>(null);
    const canEdit =
        isAdmin &&
        plan !== null &&
        !plan.approved;
    const readOnlyNote = plan?.approved
        ? "This exam plan is approved and can no longer be changed. Notes on exams can still be added."
        : "Only exam planners can change the plan. You can add a note to any exam.";

    //Month overview
    if (!selectedDate) {
        return (
            <aside
                className="cal-panel"
                aria-label="Exams this month"
            >
                <h2>
                    {monthName} {year}
                </h2>
                {planError && (
                    <p
                        className="via-field-error"
                        role="alert"
                    >
                        The exam plan could not be loaded:{" "}
                        {planError}
                    </p>
                )}
                {planLoading && (
                    <p className="via-caption">
                        Loading the exam plan…
                    </p>
                )}
                {!planLoading && !planError && !plan && (
                    isAdmin ? (
                        <PlanForm
                            monthLabel={`${monthName} ${year}`}
                            defaultName={
                                planNameFor(monthName, year)
                            }
                            onCreate={onCreatePlan}
                        />
                    ) : (
                        <p className="via-caption">
                            There is no exam plan for{" "}
                            {monthName} {year} yet.
                        </p>
                    )
                )}
                {plan && (
                    <>
                        <p className="via-caption">
                            {
                                visibleExams.length === 0
                                    ? "No exams in this view."
                                    : `${visibleExams.length} exam${
                                        visibleExams.length === 1
                                            ? ""
                                            : "s"
                                    } in this view.`
                            }
                            {" "}
                            {
                                canEdit
                                    ? "Choose a weekday in the calendar to add or change exams."
                                    : "Choose a day in the calendar to see its exams."
                            }
                        </p>
                        {!canEdit && (
                            <p className="cal-note cal-readonly">
                                {readOnlyNote}
                            </p>
                        )}
                        {overlapError && (
                            <p className="cal-note">
                                Overlaps could not be checked:{" "}
                                {overlapError}
                            </p>
                        )}
                        {overlaps.length > 0 && (
                            <p className="cal-note cal-warning">
                                <span aria-hidden="true">
                                    ⚠{" "}
                                </span>
                                Overlaps on:{" "}
                                {[
                                    ...new Set(
                                        overlaps.map(
                                            overlap => overlap.date
                                        )
                                    )
                                ].map(date => (
                                    <button
                                        key={date}
                                        type="button"
                                        className="cal-link cal-overlap-day"
                                        onClick={() =>
                                            onSelectDate(date)
                                        }
                                    >
                                        {formatShortDate(date)}
                                    </button>
                                ))}
                            </p>
                        )}
                        {visibleExams.length > 0 && (
                            <ul className="cal-agenda">
                                {visibleExams.map(exam => (
                                    <li key={exam.id}>
                                        <button
                                            type="button"
                                            onClick={() =>
                                                onSelectDate(
                                                    exam.date
                                                )
                                            }
                                        >
                                            <span className="cal-agenda-date">
                                                {
                                                    formatShortDate(
                                                        exam.date
                                                    )
                                                }
                                            </span>
                                            <span className="cal-exam">
                                                {exam.nickname}
                                            </span>
                                            <span
                                                className="cal-agenda-info"
                                                title={examDetails(exam)}
                                            >
                                                {examDetails(exam)}
                                            </span>
                                        </button>
                                    </li>
                                ))}
                            </ul>
                        )}
                    </>
                )}
            </aside>
        );
    }

    //Selected day
    const { first, last } =
        monthBounds(year, month);
    const dayExams = visibleExams.filter(
        exam => exam.date === selectedDate
    );
    const editing = visibleExams.find(
        exam => exam.id === editingId
    );
    const dayOverlaps = overlaps.filter(
        overlap => overlap.date === selectedDate
    );
    const remove = async (id: number) => {
        setRemovingId(id);
        setProblem(null);

        try {
            await onRemove(id);

            if (id === editingId) {
                setEditingId(null);
            }
        } catch (error) {
            setProblem(getErrorMessage(error));
        } finally {
            setRemovingId(null);
        }
    };

    return (
        <aside
            className="cal-panel"
            aria-label={formatLongDate(selectedDate)}
        >
            <button
                type="button"
                className="cal-link"
                onClick={() => onSelectDate(null)}
            >
                « {monthName} overview
            </button>
            <h2>
                {formatLongDate(selectedDate)}
            </h2>

            {/* Exams this day */}
            {dayExams.length === 0 ? (
                <p className="via-caption">
                    No exams on this day in this view.
                </p>
            ) : (
                <ul className="cal-day-list">
                    {dayExams.map(exam => (
                        <li
                            key={exam.id}
                            className={
                                exam.id === editingId
                                    ? "editing"
                                    : undefined
                            }
                        >
                            <div className="cal-exam-text">
                                <strong>
                                    {exam.nickname}
                                </strong>
                                {exam.courseName && (
                                    <span>
                                        {exam.courseName}
                                    </span>
                                )}
                                <span>
                                    {examDetails(exam)}
                                </span>
                                <ExamNote
                                    exam={exam}
                                    onSave={onSaveNote}
                                />
                            </div>
                            {canEdit && (
                                <>
                                    <button
                                        type="button"
                                        className="via-button-secondary via-button-small"
                                        onClick={() =>
                                            setEditingId(exam.id)
                                        }
                                    >
                                        Edit
                                    </button>
                                    <button
                                        type="button"
                                        className="cal-remove"
                                        aria-label={
                                            `Remove ${exam.nickname} at ${exam.startTime}`
                                        }
                                        disabled={
                                            removingId === exam.id
                                        }
                                        onClick={() =>
                                            void remove(exam.id)
                                        }
                                    >
                                        ×
                                    </button>
                                </>
                            )}
                        </li>
                    ))}
                </ul>
            )}
            {problem && (
                <p
                    className="via-field-error"
                    role="alert"
                >
                    {problem}
                </p>
            )}

            {/*Overlap warnings*/}
            {overlapError && (
                <p className="cal-note">
                    Overlaps could not be checked:{" "}
                    {overlapError}
                </p>
            )}
            {dayOverlaps.length > 0 && (
                <section aria-label="Overlaps on this day">
                    <h3>Overlaps</h3>
                    <OverlapList
                        key={selectedDate}
                        overlaps={dayOverlaps}
                    />
                </section>
            )}

            {/*Booking form*/}
            {canEdit ? (
                <ExamForm
                    key={
                        `${editing?.id ?? "new"}-${savedCount}`
                    }
                    date={selectedDate}
                    firstDate={first}
                    lastDate={last}
                    monthName={monthName}
                    exam={editing}

                    //Keeps the entire plan for room checks.
                    plannedExams={exams}
                    examOptions={examOptions}
                    priorities={priorities}
                    rooms={rooms}
                    teachers={teachers}
                    planId={plan.id}
                    onSave={async exam => {
                        await onSave(exam);

                        setEditingId(null);

                        setSavedCount(
                            count => count + 1
                        );
                    }}
                    onCancel={() =>
                        editing
                            ? setEditingId(null)
                            : onSelectDate(null)
                    }
                />
            ) : (
                <p className="cal-note cal-readonly">
                    {readOnlyNote}
                </p>
            )}
        </aside>
    );
};
export default ExamPanel;