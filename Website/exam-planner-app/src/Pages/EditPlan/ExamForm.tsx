import { useState } from "react";
import type { FormEvent } from "react";
import { useNavigate } from "react-router-dom";
import { getErrorMessage } from "../../api/errorHandler.ts";
import {isWeekend, toApiTime} from "../../api/features/calendar/calendarUtils";
import type {ExamInput, PlannedExam} from "../../api/features/calendar/calendarTypes";
import {examLabel, groupByCity, matchesSearch} from "../../api/features/exams/examUtils.ts";
import type { useExams } from "../../api/features/exams/useExams.ts";
import type { useRooms } from "../../api/features/rooms/useRooms.ts";
import type { useTeachers } from "../../api/features/teachers/useTeachers.ts";
import { useOverlapPreview } from "../../api/features/overlaps/useOverlaps.ts";
import type { ExamPriority } from "../../api/features/priority/priorityTypes.ts";
import {tierName, waitingBefore} from "../../api/features/priority/priorityUtils.ts";
import { getRoomMatching } from "../../api/features/rooms/roomApi.ts";
import {matchRooms, roomWarnings} from "../../api/features/rooms/roomMatching.ts";
import { useRoomMatching } from "../../api/features/rooms/useRoomMatching.ts";
import RoomForm from "./RoomForm.tsx";
import RoomMatcher from "./RoomMatcher.tsx";
import OverlapList from "./OverlapList.tsx";
import TeacherPicker from "./TeacherPicker.tsx";
import { BookingReviews } from "./ScheduleReviews.tsx";

interface Props {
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

export default function ExamForm({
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
                                 }: Props) {
    const navigate = useNavigate();

    const [search, setSearch] = useState("");

    const [key, setKey] = useState(
        exam?.planningElementId ?? ""
    );

    const [day, setDay] = useState(
        exam?.date ?? date
    );

    const [start, setStart] = useState(
        exam ? exam.startTime : "09:00"
    );

    const [end, setEnd] = useState(
        exam ? exam.endTime : "12:00"
    );

    const [room, setRoom] = useState(
        String(exam?.roomId ?? "")
    );

    const [group, setGroup] = useState(
        exam?.groupLabel ?? ""
    );

    const [selected, setSelected] = useState(
        exam?.teachers ?? []
    );

    const [adding, setAdding] = useState(false);
    const [saving, setSaving] = useState(false);
    const [problem, setProblem] = useState("");

    const busy = saving || adding;

    const validDay =
        day >= firstDate &&
        day <= lastDate &&
        !isWeekend(day);

    const teacherIds = selected.map(t => t.id);

    const preview = useOverlapPreview(
        planId,
        key && validDay && start && start < end
            ? {
                sessionId: exam?.id,
                planningElementId: key,
                examDate: day,
                startTime: toApiTime(start),
                endTime: toApiTime(end),
                teacherIds
            }
            : null
    );

    const sameDay = plannedExams.filter(
        e => e.date === day && e.id !== exam?.id
    );

    const matching = useRoomMatching(
        key,
        day,
        exam?.id
    );

    const chosen = examOptions.exams.find(
        e => e.planningElementId === key
    );

    const note =
        plannedExams.find(
            e => e.planningElementId === key
        )?.note ?? chosen?.remarks;

    const format = chosen?.examFormat ?? "";

    const tiers = new Map(
        priorities.map(p => [p.planningElementId, p])
    );

    const priority = tiers.get(key);

    const waiting = waitingBefore(
        priority,
        priorities
    ).filter(p => p.planningElementId !== key);

    const planned = new Set(
        plannedExams
            .filter(e => e.id !== exam?.id)
            .map(e => e.planningElementId)
    );

    const shown = examOptions.exams.filter(
        e =>
            e.planningElementId === key ||
            matchesSearch(e, search)
    );

    const campuses = rooms.campuses.filter(
        c => !c.isVirtual
    );

    async function submit(event: FormEvent) {
        event.preventDefault();

        if (busy) return;

        if (!key) {
            return setProblem("Choose an exam.");
        }

        if (!validDay) {
            return setProblem(
                `Choose a weekday in ${monthName}.`
            );
        }

        if (!start || !end) {
            if (
                start ||
                end ||
                !exam ||
                exam.startTime ||
                exam.endTime
            ) {
                return setProblem(
                    "Choose both times. Only existing untimed exams may stay untimed."
                );
            }
        } else if (start >= end) {
            return setProblem(
                "The exam has to end after it starts."
            );
        }

        if (matching.loading || !matching.data) {
            return setProblem(
                "Check room availability first."
            );
        }

        if (!room && !matching.data.isVirtual) {
            return setProblem("Choose a room.");
        }

        setSaving(true);
        setProblem("");

        try {
            let roomId: number | null = null;

            if (room) {
                const fresh = await getRoomMatching({
                    planningElementId: key,
                    date: day,
                    excludeSessionId: exam?.id
                });

                const candidate = matchRooms(
                    fresh,
                    format
                ).find(
                    c => String(c.room.id) === room
                );

                if (!candidate) {
                    matching.refresh();

                    throw new Error(
                        "The room no longer exists. Choose another room."
                    );
                }

                const warnings = roomWarnings(
                    candidate,
                    fresh,
                    sameDay
                );

                if (
                    warnings.length &&
                    !window.confirm(
                        warnings.join("\n\n") +
                        "\n\nSave this room assignment anyway?"
                    )
                ) {
                    matching.refresh();
                    return;
                }

                roomId = candidate.room.id;
            }

            await onSave({
                id: exam?.id,
                planningElementId: key,
                date: day,
                startTime: start,
                endTime: end,
                roomId,
                groupLabel: group.trim(),
                teacherIds,
                rowVersion: exam?.rowVersion
            });
        } catch (e) {
            setProblem(getErrorMessage(e));
        } finally {
            setSaving(false);
        }
    }
    return (
        <form
            className="cal-form"
            onSubmit={submit}
            noValidate
        >
            <h3>
                {exam
                    ? `Edit ${exam.nickname}`
                    : "Add exam"}
            </h3>
            <div className="cal-field">
                <label htmlFor="cal-exam-select">
                    Exam
                </label>
                <input
                    type="search"
                    aria-label="Search exams"
                    placeholder="Search by class, course or campus"
                    value={search}
                    onChange={e =>
                        setSearch(e.target.value)
                    }
                    disabled={busy || examOptions.loading}
                />
                <select
                    id="cal-exam-select"
                    value={key}
                    disabled={busy || examOptions.loading}
                    onChange={e => {
                        setKey(e.target.value);
                        setRoom("");
                        setProblem("");
                    }}
                >
                    <option value="">
                        {examOptions.loading
                            ? "Loading exams…"
                            : shown.length
                                ? "Choose an exam"
                                : "No matching exams"}
                    </option>
                    {exam &&
                        !examOptions.exams.some(
                            e =>
                                e.planningElementId ===
                                exam.planningElementId
                        ) && (
                            <option
                                value={exam.planningElementId}
                            >
                                {exam.nickname} – {exam.courseName}
                            </option>
                        )}
                    {groupByCity(shown, chosen?.city).map(g => (
                        <optgroup
                            key={g.city}
                            label={g.city}
                        >
                            {g.exams.map(e => (
                                <option
                                    key={e.planningElementId}
                                    value={e.planningElementId}
                                >
                                    {examLabel(e)}

                                    {tiers.has(e.planningElementId) &&
                                        ` (priority ${tiers.get(e.planningElementId)?.tier})`}

                                    {planned.has(e.planningElementId) &&
                                        " (planned)"}
                                </option>
                            ))}
                        </optgroup>
                    ))}
                </select>
            </div>
            {chosen && (
                <p className="cal-note cal-exam-facts">
                    {[
                        format,
                        chosen.examinerType,
                        chosen.classes.length
                            ? `Classes: ${chosen.classes.length}`
                            : ""
                    ]
                        .filter(Boolean)
                        .join(" · ")}
                </p>
            )}
            {note && (
                <p className="cal-exam-note-text">
                    <strong>Exam note</strong> {note}
                </p>
            )}
            {priority && (
                <p className="cal-note">
                    Priority {priority.tier} ·{" "}
                    {tierName(priority.tier)}
                    {priority.planned && " (already planned)"}
                </p>
            )}
            {priority &&
                !priority.planned &&
                waiting.length > 0 && (
                    <p className="cal-warning">
                        Higher priority exams still waiting at{" "}
                        {priority.city} ({waiting.length}) ·{" "}
                        {waiting
                            .slice(0, 3)
                            .map(p => p.nickname)
                            .join(", ")}
                        {waiting.length > 3 && "…"}.
                        You can still plan this exam first.
                    </p>
                )}
            {examOptions.error && (
                <p className="via-field-error" role="alert">
                    {examOptions.error}
                </p>
            )}
            {!examOptions.loading &&
                !examOptions.error &&
                !examOptions.exams.length && (
                    <button
                        type="button"
                        className="cal-link"
                        onClick={() => navigate("/import")}
                    >
                        Import data
                    </button>
                )}
            <label className="cal-field">
                Date
                <input
                    type="date"
                    min={firstDate}
                    max={lastDate}
                    value={day}
                    disabled={busy}
                    onChange={e => {
                        setDay(e.target.value);
                        setProblem("");
                    }}
                />
            </label>
            <div className="cal-field-row">
                <label className="cal-field">
                    Starts
                    <input
                        type="time"
                        step="300"
                        value={start}
                        onChange={e =>
                            setStart(e.target.value)
                        }
                        disabled={busy}
                    />
                </label>
                <label className="cal-field">
                    Ends
                    <input
                        type="time"
                        step="300"
                        value={end}
                        onChange={e =>
                            setEnd(e.target.value)
                        }
                        disabled={busy}
                    />
                </label>
            </div>
            <label className="cal-field">
                Group (optional)
                <input
                    value={group}
                    maxLength={50}
                    placeholder="For example Group A"
                    onChange={e =>
                        setGroup(e.target.value)
                    }
                    disabled={busy}
                />
            </label>
            <RoomMatcher
                key={key}
                matching={matching}
                examFormat={format}
                sameDayExams={sameDay}
                groupLabel={group}
                roomKey={room}
                disabled={busy}
                onChange={value => {
                    setRoom(value);
                    setProblem("");
                }}
            />
            {rooms.error && (
                <p role="alert" className="via-field-error">
                    {rooms.error}
                </p>
            )}
            {adding ? (
                <RoomForm
                    campuses={campuses}
                    defaultCampusId={matching.data?.campusId}
                    onAdd={rooms.addRoom}
                    onCancel={() => setAdding(false)}
                    onAdded={r => {
                        setRoom(String(r.id));
                        setAdding(false);
                        matching.refresh();
                    }}
                />
            ) : matching.data && (
                <button
                    type="button"
                    className="cal-link"
                    disabled={
                        saving ||
                        rooms.loading ||
                        !!rooms.error ||
                        !campuses.length
                    }
                    onClick={() => setAdding(true)}
                >
                    Add a new room
                </button>
            )}
            <TeacherPicker
                selected={selected}
                onChange={setSelected}
                teachers={teachers}
            />
            <BookingReviews
                date={day}
                selected={selected}
            />
            <div aria-live="polite">
                {preview.failed && (
                    <p className="cal-note">
                        Overlaps could not be checked.
                        You can still save.
                    </p>
                )}
                {preview.overlaps.length > 0 && (
                    <>
                        <p className="cal-note">
                            This booking overlaps.
                            You can still save it.
                        </p>
                        <OverlapList overlaps={preview.overlaps} />
                    </>
                )}
            </div>
            {problem && (
                <p role="alert" className="via-field-error">
                    {problem}
                </p>
            )}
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
                        (!room && !matching.data.isVirtual)
                    }
                >
                    {saving
                        ? "Saving…"
                        : exam
                            ? "Save changes"
                            : "Add exam"}
                </button>
            </div>
        </form>
    );
}