import { useState } from "react";
import type { FormEvent } from "react";
import { useNavigate } from "react-router-dom";
import { getErrorMessage } from "../../api/errorHandler.ts";
import {isWeekend} from "../../api/features/calendar/calendarUtils";
import type {ExamInput, PlannedExam} from "../../api/features/calendar/calendarTypes";
import {examLabel, groupByCity, matchesSearch} from "../../api/features/exams/examUtils.ts";
import type {useExams} from "../../api/features/exams/useExams.ts";
import type {useRooms} from "../../api/features/rooms/useRooms.ts";
import {getRoomMatching} from "../../api/features/rooms/roomApi.ts";
import {matchRooms, roomWarnings} from "../../api/features/rooms/roomMatching.ts";
import {useRoomMatching} from "../../api/features/rooms/useRoomMatching.ts";
import RoomForm from "./RoomForm.tsx";
import RoomMatcher from "./RoomMatcher.tsx";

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
    rooms: ReturnType<typeof useRooms>;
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
        rooms,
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

    const [addingRoom, setAddingRoom] =
        useState(false);

    const [saving, setSaving] =
        useState(false);

    const [problem, setProblem] =
        useState<string | null>(null);

    //Room matching
    const matching = useRoomMatching(
        examKey,
        examDate,
        exam?.id
    );

    const chosenExam = examOptions.exams.find(
        item => item.planningElementId === examKey
    );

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

        if (matching.data.isVirtual) {
            return setProblem(
                "This virtual exam does not need a physical room. " +
                "Roomless creation requires the schedule API to support it."
            );
        }

        if (!roomKey) {
            return setProblem(
                "Choose a room, or add a new one."
            );
        }

        setSaving(true);
        setProblem(null);

        try {
            //Rechecks the latest room list, bookings and capacity before saving.
            const fresh = await getRoomMatching({
                planningElementId: examKey,
                date: examDate,
                excludeSessionId: exam?.id
            });

            if (fresh.isVirtual) {
                matching.refresh();

                throw new Error(
                    "This virtual exam no longer requires a physical room."
                );
            }

            const candidate = matchRooms(
                fresh,
                examFormat
            ).find(
                item => String(item.room.id) === roomKey
            );

            if (!candidate || !candidate.available) {
                matching.refresh();

                throw new Error(
                    "The selected room is no longer available " +
                    "on this date. Choose another room."
                );
            }

            const warnings = roomWarnings(
                candidate,
                fresh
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

            await onSave({
                id: exam?.id,
                planningElementId: examKey,
                date: examDate,
                startTime,
                endTime,
                roomId: candidate.room.id,
                groupLabel: groupLabel.trim(),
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
                groupLabel={groupLabel}
                roomKey={roomKey}
                onChange={value => {
                    setRoomKey(value);
                    setProblem(null);
                }}
                disabled={busy}
            />

            {matching.data?.isVirtual && (
                <p className="cal-note cal-warning">
                    The current schedule API requires a room
                    for new sessions. Virtual exams cannot be
                    saved from this room-matching form until
                    roomless scheduling is supported.
                </p>
            )}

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
            ) : matching.data && !matching.data.isVirtual && (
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
                        matching.data.isVirtual ||
                        !roomKey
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