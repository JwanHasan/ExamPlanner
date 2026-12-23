import { useState } from "react";
import type { FormEvent } from "react";
import { useNavigate } from "react-router-dom";
import { getErrorMessage } from "../../api/errorHandler.ts";
import {isWeekend, toApiTime} from "../../api/features/calendar/calendarUtils";
import type {ExamInput, PlannedExam} from "../../api/features/calendar/calendarTypes";
import {examLabel, groupByCity, matchesSearch} from "../../api/features/exams/examUtils.ts";
import type {useExams} from "../../api/features/exams/useExams.ts";
import type {useRooms} from "../../api/features/rooms/useRooms.ts";
import type {useTeachers} from "../../api/features/teachers/useTeachers.ts";
import {useOverlapPreview} from "../../api/features/overlaps/useOverlaps.ts";
import type {ExamPriority} from "../../api/features/priority/priorityTypes.ts";
import {tierName, waitingBefore} from "../../api/features/priority/priorityUtils.ts";
import {getRoomMatching} from "../../api/features/rooms/roomApi.ts";
import {matchRooms, roomWarnings} from "../../api/features/rooms/roomMatching.ts";
import {useRoomMatching} from "../../api/features/rooms/useRoomMatching.ts";
import RoomForm from "./RoomForm.tsx";
import RoomMatcher from "./RoomMatcher.tsx";
import OverlapList from "./OverlapList.tsx";
import TeacherPicker from "./TeacherPicker.tsx";

const DEFAULT_START = "09:00";
const DEFAULT_END = "12:00";

interface ExamFormProps {
    date: string;
    firstDate: string;
    lastDate: string;
    monthName: string;
    exam?: PlannedExam;
    plannedExams: PlannedExam[];
    examOptions: ReturnType<typeof useExams>;
    priorities: ExamPriority[];
    rooms: ReturnType<typeof useRooms>;
    teachers: ReturnType<typeof useTeachers>;
    planId: number;
    onSave: (exam: ExamInput) => Promise<void>;
    onCancel: () => void;
}

const ExamForm = (props: ExamFormProps) => {
    const {
        date,
        firstDate,
        lastDate,
        monthName,
        exam,
        plannedExams,
        examOptions,
        priorities,
        rooms,
        teachers,
        planId,
        onSave,
        onCancel
    } = props;

    const navigate = useNavigate();

    const [search, setSearch] = useState("");

    const [examKey, setExamKey] =
        useState(exam?.planningElementId ?? "");

    const [examDate, setExamDate] =
        useState(exam?.date ?? date);

    const [startTime, setStartTime] =
        useState(exam ? exam.startTime : DEFAULT_START);

    const [endTime, setEndTime] =
        useState(exam ? exam.endTime : DEFAULT_END);

    const [roomKey, setRoomKey] =
        useState(
            exam?.roomId == null
                ? ""
                : String(exam.roomId)
        );

    const [groupLabel, setGroupLabel] =
        useState(exam?.groupLabel ?? "");

    const [chosenTeachers, setChosenTeachers] =
        useState(exam?.teachers ?? []);

    const [addingRoom, setAddingRoom] =
        useState(false);

    const [saving, setSaving] =
        useState(false);

    const [problem, setProblem] =
        useState<string | null>(null);

    //Overlaps this booking would cause
    const complete = examKey !== "" && examDate >= firstDate && examDate <= lastDate && !isWeekend(examDate)
        && startTime !== "" && startTime < endTime;
    const preview = useOverlapPreview(planId, complete
        ? {
            sessionId: exam?.id,
            planningElementId: examKey,
            examDate,
            startTime: toApiTime(startTime),
            endTime: toApiTime(endTime),
            teacherIds: chosenTeachers.map(teacher => teacher.id)
        }
        : null);

    //Other exams on the chosen day, to say who has a booked room
    const sameDayExams = plannedExams.filter(
        item => item.date === examDate && item.id !== exam?.id
    );

    //Room matching
    const matching = useRoomMatching(
        examKey,
        examDate,
        exam?.id
    );

    const chosenExam = examOptions.exams.find(
        item => item.planningElementId === examKey
    );

    //The PO's priority order. Only informs: it never stops a booking.
    const priorityOf = new Map(priorities.map(item => [item.planningElementId, item]));
    const chosenPriority = priorityOf.get(examKey);
    const waiting = waitingBefore(chosenPriority, priorities)
        .filter(item => item.planningElementId !== examKey);

    const examFormat =
        chosenExam?.examFormat ?? "";

    const plannedIds = new Set(
        plannedExams
            .filter(item => item.id !== exam?.id)
            .map(item => item.planningElementId)
    );

    const shownExams = examOptions.exams.filter(
        item =>
            item.planningElementId === examKey ||
            matchesSearch(item, search)
    );

    const examGroups = groupByCity(
        shownExams,
        chosenExam?.city
    );

    const missingExam =
        exam !== undefined &&
        !examOptions.exams.some(
            item =>
                item.planningElementId === exam.planningElementId
        );

    const physicalCampuses = rooms.campuses.filter(
        campus => !campus.isVirtual
    );

    const busy = saving || addingRoom;

    //Changes a selected exam
    const changeExam = (value: string) => {
        setExamKey(value);

        //A room suitable for the previous exam may not be suitable for the new exam.
        setRoomKey("");
        setProblem(null);
    };

    //Saves exam
    const submit = async (event: FormEvent) => {
        event.preventDefault();

        if (busy) {
            return;
        }

        if (!examKey) {
            return setProblem("Choose an exam.");
        }

        if (
            !examDate ||
            examDate < firstDate ||
            examDate > lastDate
        ) {
            return setProblem(
                `Choose a date in ${monthName}.`
            );
        }

        if (isWeekend(examDate)) {
            return setProblem(
                "Exams can only be planned on weekdays."
            );
        }

        if (
            Boolean(startTime) !== Boolean(endTime)
        ) {
            return setProblem(
                "Choose both a start and an end time, " +
                "or leave both unassigned for an existing untimed session."
            );
        }

        if (!exam && !startTime) {
            return setProblem(
                "Choose the start and end times for the new exam."
            );
        }

        if (
            exam &&
            !startTime &&
            (exam.startTime || exam.endTime)
        ) {
            return setProblem(
                "The current schedule API cannot clear existing times. " +
                "Keep or change the times instead."
            );
        }

        if (startTime && startTime >= endTime) {
            return setProblem(
                "The exam has to end after it starts."
            );
        }

        if (!matching.data || matching.loading) {
            return setProblem(
                "Check room availability first."
            );
        }

        if (!roomKey && !matching.data.isVirtual) {
            return setProblem(
                "Choose a room, or add a new one."
            );
        }

        setSaving(true);
        setProblem(null);

        try {
            //An online exam can be saved without a room.
            let roomId: number | null = null;

            if (roomKey) {
                //Rechecks the latest room list, bookings and capacity before saving.
                const fresh = await getRoomMatching({
                    planningElementId: examKey,
                    date: examDate,
                    excludeSessionId: exam?.id
                });

                const candidate = matchRooms(
                    fresh,
                    examFormat
                ).find(
                    item => String(item.room.id) === roomKey
                );

                if (!candidate) {
                    matching.refresh();

                    throw new Error(
                        "The selected room no longer exists. Choose another room."
                    );
                }

                //Booked, wrong campus or too small: the planner is told and decides.
                const warnings = roomWarnings(
                    candidate,
                    fresh,
                    sameDayExams
                );

                if (
                    warnings.length > 0 &&
                    !window.confirm(
                        `${warnings.join("\n\n")}\n\n` +
                        "Save this room assignment anyway?"
                    )
                ) {
                    matching.refresh();
                    return;
                }

                roomId = candidate.room.id;
            }

            await onSave({
                id: exam?.id,
                planningElementId: examKey,
                date: examDate,
                startTime,
                endTime,
                roomId,
                groupLabel: groupLabel.trim(),
                teacherIds: chosenTeachers.map(teacher => teacher.id),
                rowVersion: exam?.rowVersion
            });
        } catch (error) {
            setProblem(
                getErrorMessage(error)
            );
        } finally {
            setSaving(false);
        }
    };

    return (
        <form
            className="cal-form"
            onSubmit={submit}
            noValidate
        >
            <h3>
                {exam ? `Edit ${exam.nickname}` : "Add exam"}
            </h3>

            {/* ---------- Exam ---------- */}
            <div className="cal-field">
                <label htmlFor="cal-exam-select">
                    Exam
                </label>

                <input
                    type="search"
                    aria-label="Search exams"
                    placeholder="Search by class, course or campus"
                    value={search}
                    onChange={
                        event => setSearch(event.target.value)
                    }
                    disabled={busy || examOptions.loading}
                />

                <select
                    id="cal-exam-select"
                    value={examKey}
                    onChange={
                        event => changeExam(event.target.value)
                    }
                    disabled={busy || examOptions.loading}
                >
                    <option value="">
                        {
                            examOptions.loading
                                ? "Loading exams…"
                                : shownExams.length === 0
                                    ? "No exams match the search"
                                    : "Choose an exam"
                        }
                    </option>

                    {missingExam && (
                        <option value={exam.planningElementId}>
                            {exam.nickname} – {exam.courseName}
                        </option>
                    )}

                    {examGroups.map(group => (
                        <optgroup
                            key={group.city}
                            label={group.city}
                        >
                            {group.exams.map(item => (
                                <option
                                    key={item.planningElementId}
                                    value={item.planningElementId}
                                >
                                    {examLabel(item)}

                                    {
                                        priorityOf.has(item.planningElementId)
                                            ? ` (priority ${priorityOf.get(item.planningElementId)!.tier})`
                                            : ""
                                    }

                                    {
                                        plannedIds.has(
                                            item.planningElementId
                                        )
                                            ? " (planned)"
                                            : ""
                                    }
                                </option>
                            ))}
                        </optgroup>
                    ))}
                </select>
            </div>

            {chosenExam && (
                <p className="cal-note cal-exam-facts">
                    {
                        [
                            chosenExam.examFormat,

                            chosenExam.examinerType,

                            chosenExam.classes.length > 0
                                ? `${chosenExam.classes.length} class${
                                    chosenExam.classes.length === 1
                                        ? ""
                                        : "es"
                                }`
                                : ""
                        ]
                            .filter(Boolean)
                            .join(" · ")
                    }
                </p>
            )}

            {chosenPriority && (
                <p className="cal-note cal-exam-facts">
                    Priority {chosenPriority.tier}: {tierName(chosenPriority.tier)}
                    {chosenPriority.planned ? " (already planned)" : ""}
                </p>
            )}

            {chosenPriority && !chosenPriority.planned && waiting.length > 0 && (
                <p className="cal-warning">
                    {waiting.length} exam{waiting.length === 1 ? "" : "s"} with a higher priority at {chosenPriority.city}
                    {waiting.length === 1 ? " is" : " are"} not planned yet
                    ({waiting.slice(0, 3).map(item => item.nickname).join(", ")}
                    {waiting.length > 3 ? ", …" : ""}).
                    You can still plan this exam first.
                </p>
            )}

            {examOptions.error && (
                <p
                    className="via-field-error"
                    role="alert"
                >
                    The exams could not be loaded:
                    {" "}{examOptions.error}
                </p>
            )}

            {
                !examOptions.loading &&
                !examOptions.error &&
                examOptions.exams.length === 0 && (
                    <p className="cal-note">
                        No exams yet. Import the planning
                        elements first.{" "}

                        <button
                            type="button"
                            className="cal-link"
                            onClick={() => navigate("/import")}
                        >
                            Import data
                        </button>
                    </p>
                )
            }

            {/* ---------- Date & Time ---------- */}
            <label className="cal-field">
                <span>Date</span>

                <input
                    type="date"
                    value={examDate}
                    min={firstDate}
                    max={lastDate}
                    onChange={event => {
                        setExamDate(event.target.value);
                        setProblem(null);
                    }}
                    disabled={busy}
                />
            </label>

            <div className="cal-field-row">
                <label className="cal-field">
                    <span>Starts</span>

                    <input
                        type="time"
                        step="300"
                        value={startTime}
                        onChange={
                            event => setStartTime(
                                event.target.value
                            )
                        }
                        disabled={busy}
                    />
                </label>

                <label className="cal-field">
                    <span>Ends</span>

                    <input
                        type="time"
                        step="300"
                        value={endTime}
                        onChange={
                            event => setEndTime(
                                event.target.value
                            )
                        }
                        disabled={busy}
                    />
                </label>
            </div>

            {/* ---------- Group ---------- */}
            <label className="cal-field">
                <span>
                    Group{" "}
                    <em className="cal-optional">
                        (optional)
                    </em>
                </span>

                <input
                    type="text"
                    placeholder="For example Group A"
                    maxLength={50}
                    value={groupLabel}
                    onChange={
                        event => setGroupLabel(
                            event.target.value
                        )
                    }
                    disabled={busy}
                />
            </label>

            {/* ---------- Room Matching ---------- */}
            <RoomMatcher
                key={examKey}
                matching={matching}
                examFormat={examFormat}
                sameDayExams={sameDayExams}
                groupLabel={groupLabel}
                roomKey={roomKey}
                onChange={value => {
                    setRoomKey(value);
                    setProblem(null);
                }}
                disabled={busy}
            />

            {rooms.error && (
                <p
                    className="via-field-error"
                    role="alert"
                >
                    Room creation data could not be loaded:
                    {" "}{rooms.error}
                </p>
            )}

            {/* ---------- Adding a New Room ---------- */}
            {addingRoom ? (
                <RoomForm
                    campuses={physicalCampuses}
                    defaultCampusId={matching.data?.campusId}
                    onAdd={rooms.addRoom}
                    onAdded={room => {
                        setRoomKey(String(room.id));
                        setAddingRoom(false);
                        matching.refresh();
                    }}
                    onCancel={() => setAddingRoom(false)}
                />
            ) : matching.data && (
                <button
                    type="button"
                    className="cal-link"
                    disabled={
                        saving ||
                        rooms.loading ||
                        !!rooms.error ||
                        physicalCampuses.length === 0
                    }
                    onClick={() => setAddingRoom(true)}
                >
                    Add a new room
                </button>
            )}

            {/* ---------- Teachers ---------- */}
            <TeacherPicker selected={chosenTeachers} onChange={setChosenTeachers} teachers={teachers} />

            {/* Overlaps this booking would cause: information only, the button below stays usable */}
            <div aria-live="polite">
                {preview.failed && <p className="cal-note">Overlaps could not be checked. You can still save.</p>}
                {preview.overlaps.length > 0 && (
                    <>
                        <p className="cal-note">This booking overlaps. You can still save it.</p>
                        <OverlapList overlaps={preview.overlaps} />
                    </>
                )}
            </div>

            {/* ---------- Errors ---------- */}
            {problem && (
                <p
                    className="via-field-error"
                    role="alert"
                >
                    {problem}
                </p>
            )}

            {/* ---------- Buttons ---------- */}
            <div className="cal-form-actions">
                <button
                    type="button"
                    className="via-button-secondary"
                    onClick={onCancel}
                    disabled={busy}
                >
                    Cancel
                </button>

                <button
                    type="submit"
                    className="via-button"
                    disabled={
                        busy ||
                        matching.loading ||
                        !matching.data ||
                        (!roomKey && !matching.data.isVirtual)
                    }
                >
                    {
                        saving
                            ? "Saving…"
                            : exam
                                ? "Save changes"
                                : "Add exam"
                    }
                </button>
            </div>
        </form>
    );
};

export default ExamForm;