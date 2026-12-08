import { useState } from "react";
import type { FormEvent } from "react";
import { useNavigate } from "react-router-dom";
import { getErrorMessage } from "../../api/errorHandler.ts";
import { examTime, examsAtTheSameTime, isWeekend, toApiTime } from "../../api/features/calendar/calendarUtils";
import type { ExamInput, PlannedExam } from "../../api/features/calendar/calendarTypes";
import { examLabel, groupByCity, matchesSearch } from "../../api/features/exams/examUtils.ts";
import type { useExams } from "../../api/features/exams/useExams.ts";
import { groupByCampus } from "../../api/features/rooms/roomUtils.ts";
import type { useRooms } from "../../api/features/rooms/useRooms.ts";
import type { useTeachers } from "../../api/features/teachers/useTeachers.ts";
import { useOverlapPreview } from "../../api/features/overlaps/useOverlaps.ts";
import RoomForm from "./RoomForm.tsx";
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
    rooms: ReturnType<typeof useRooms>;
    teachers: ReturnType<typeof useTeachers>;
    planId: number;
    onSave: (exam: ExamInput) => Promise<void>;
    onCancel: () => void;
}

const ExamForm = (props: ExamFormProps) => {
    const { date, firstDate, lastDate, monthName, exam, plannedExams, examOptions, rooms, teachers, planId, onSave, onCancel } = props;
    const navigate = useNavigate();

    const [search, setSearch] = useState("");
    const [examKey, setExamKey] = useState(exam?.planningElementId ?? "");
    const [examDate, setExamDate] = useState(exam?.date ?? date);
    const [startTime, setStartTime] = useState(exam?.startTime ?? DEFAULT_START);
    const [endTime, setEndTime] = useState(exam?.endTime ?? DEFAULT_END);
    const [roomKey, setRoomKey] = useState(exam ? String(exam.roomId) : "");
    const [groupLabel, setGroupLabel] = useState(exam?.groupLabel ?? "");
    const [chosenTeachers, setChosenTeachers] = useState(exam?.teachers ?? []);
    const [addingRoom, setAddingRoom] = useState(false);
    const [saving, setSaving] = useState(false);
    const [problem, setProblem] = useState<string | null>(null);

    const chosenExam = examOptions.exams.find(item => item.planningElementId === examKey);
    const chosenRoom = rooms.rooms.find(room => String(room.id) === roomKey);
    const examCampus = chosenExam?.city;

    const plannedIds = new Set(plannedExams.filter(item => item.id !== exam?.id).map(item => item.planningElementId));
    const shownExams = examOptions.exams.filter(item => item.planningElementId === examKey || matchesSearch(item, search));
    const examGroups = groupByCity(shownExams, examCampus);
    const roomGroups = groupByCampus(rooms.rooms, examCampus);
    const missingExam = exam !== undefined && !examOptions.exams.some(item => item.planningElementId === exam.planningElementId);
    const missingRoom = exam !== undefined && !rooms.rooms.some(room => room.id === exam.roomId);
    const bookings = new Map(
        examsAtTheSameTime(plannedExams, examDate, startTime, endTime, exam?.id).map(item => [item.roomId, item]));
    const booking = chosenRoom ? bookings.get(chosenRoom.id) : undefined;

    const warnings = [
        chosenExam?.city && chosenRoom && chosenRoom.campus !== chosenExam.city
            ? `This room is in ${chosenRoom.campus}, but the exam belongs to ${chosenExam.city}.`
            : null,
        chosenRoom && booking
            ? `${chosenRoom.name} is already booked ${examTime(booking)} for ${booking.nickname}.`
            : null
    ].filter((warning): warning is string => warning !== null);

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

    const submit = async (event: FormEvent) => {
        event.preventDefault();

        if (!examKey) return setProblem("Choose an exam.");
        if (!examDate || examDate < firstDate || examDate > lastDate) return setProblem(`Choose a date in ${monthName}.`);
        if (isWeekend(examDate)) return setProblem("Exams can only be planned on weekdays.");
        if (!startTime || !endTime) return setProblem("Choose when the exam starts and ends.");
        if (startTime >= endTime) return setProblem("The exam has to end after it starts.");
        if (!roomKey) return setProblem("Choose a room, or add a new one.");

        setSaving(true);
        setProblem(null);
        try {
            await onSave({
                id: exam?.id,
                planningElementId: examKey,
                date: examDate,
                startTime,
                endTime,
                roomId: Number(roomKey),
                groupLabel: groupLabel.trim(),
                teacherIds: chosenTeachers.map(teacher => teacher.id),
                rowVersion: exam?.rowVersion
            });
        } catch (error) {
            setProblem(getErrorMessage(error));
            setSaving(false);
        }
    };

    return (
        <form className="cal-form" onSubmit={submit} noValidate>
            <h3>{exam ? `Edit ${exam.nickname}` : "Add exam"}</h3>

            {/* Exam */}
            <div className="cal-field">
                <label htmlFor="cal-exam-select">Exam</label>
                <input
                    type="search"
                    aria-label="Search exams"
                    placeholder="Search by class, course or campus"
                    value={search}
                    onChange={event => setSearch(event.target.value)}
                    disabled={examOptions.loading}
                />
                <select
                    id="cal-exam-select"
                    value={examKey}
                    onChange={event => setExamKey(event.target.value)}
                    disabled={examOptions.loading}
                >
                    <option value="">
                        {examOptions.loading ? "Loading exams…" : shownExams.length === 0 ? "No exams match the search" : "Choose an exam"}
                    </option>
                    {missingExam && <option value={exam.planningElementId}>{exam.nickname} – {exam.courseName}</option>}
                    {examGroups.map(group => (
                        <optgroup key={group.city} label={group.city}>
                            {group.exams.map(item => (
                                <option key={item.planningElementId} value={item.planningElementId}>
                                    {examLabel(item)}{plannedIds.has(item.planningElementId) ? " (planned)" : ""}
                                </option>
                            ))}
                        </optgroup>
                    ))}
                </select>
            </div>
            {chosenExam && (
                <p className="cal-note cal-exam-facts">
                    {[chosenExam.examFormat, chosenExam.examinerType, chosenExam.classes.length > 0 ? `${chosenExam.classes.length} class${chosenExam.classes.length === 1 ? "" : "es"}` : ""]
                        .filter(Boolean)
                        .join(" · ")}
                </p>
            )}
            {examOptions.error && <p className="via-field-error" role="alert">The exams could not be loaded: {examOptions.error}</p>}
            {!examOptions.loading && !examOptions.error && examOptions.exams.length === 0 && (
                <p className="cal-note">
                    No exams yet. They are made when the planning elements are imported.{" "}
                    <button type="button" className="cal-link" onClick={() => navigate("/import")}>Import data</button>
                </p>
            )}

            {/* Date and time */}
            <label className="cal-field">
                <span>Date</span>
                <input type="date" value={examDate} min={firstDate} max={lastDate} onChange={event => setExamDate(event.target.value)} />
            </label>
            <div className="cal-field-row">
                <label className="cal-field">
                    <span>Starts</span>
                    <input type="time" step="300" value={startTime} onChange={event => setStartTime(event.target.value)} />
                </label>
                <label className="cal-field">
                    <span>Ends</span>
                    <input type="time" step="300" value={endTime} onChange={event => setEndTime(event.target.value)} />
                </label>
            </div>

            {/* Room */}
            <label className="cal-field">
                <span>Room</span>
                <select value={roomKey} onChange={event => setRoomKey(event.target.value)} disabled={rooms.loading}>
                    <option value="">{rooms.loading ? "Loading rooms…" : rooms.rooms.length === 0 ? "No rooms yet" : "Choose a room"}</option>
                    {missingRoom && <option value={String(exam.roomId)}>{exam.roomName}</option>}
                    {roomGroups.map(group => (
                        <optgroup key={group.campus} label={group.campus}>
                            {group.rooms.map(room => (
                                <option key={room.id} value={String(room.id)}>
                                    {room.name} ({room.capacity} seats){bookings.has(room.id) ? ` – booked ${examTime(bookings.get(room.id)!)}` : ""}
                                </option>
                            ))}
                        </optgroup>
                    ))}
                </select>
            </label>
            {warnings.map(warning => <p key={warning} className="cal-note cal-warning">{warning}</p>)}
            {rooms.error && <p className="via-field-error" role="alert">The rooms could not be loaded: {rooms.error}</p>}
            {addingRoom ? (
                <RoomForm
                    campuses={rooms.campuses}
                    defaultCampusId={chosenExam?.campusId}
                    onAdd={rooms.addRoom}
                    onAdded={room => {
                        setRoomKey(String(room.id));
                        setAddingRoom(false);
                    }}
                    onCancel={() => setAddingRoom(false)}
                />
            ) : (
                <button type="button" className="cal-link" onClick={() => setAddingRoom(true)}>
                    Add a new room
                </button>
            )}

            {/* Group */}
            <label className="cal-field">
                <span>Group <em className="cal-optional">(optional)</em></span>
                <input
                    type="text"
                    placeholder="For example Group A"
                    maxLength={50}
                    value={groupLabel}
                    onChange={event => setGroupLabel(event.target.value)}
                />
            </label>

            {/* Teachers */}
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

            {problem && <p className="via-field-error" role="alert">{problem}</p>}

            {/* Buttons */}
            <div className="cal-form-actions">
                <button type="button" className="via-button-secondary" onClick={onCancel} disabled={saving}>
                    Cancel
                </button>
                <button type="submit" className="via-button" disabled={saving}>
                    {saving ? "Saving…" : exam ? "Save changes" : "Add exam"}
                </button>
            </div>
        </form>
    );
};

export default ExamForm;
