import { useState } from "react";
import {
    matchRooms,
    requiredSeats,
    roomSizePreference,
    roomWarnings
} from "../../api/features/rooms/roomMatching.ts";
import type {
    useRoomMatching
} from "../../api/features/rooms/useRoomMatching.ts";
import type {
    PlannedExam
} from "../../api/features/calendar/calendarTypes.ts";

interface RoomMatcherProps {
    matching: ReturnType<typeof useRoomMatching>;
    examFormat: string;
    sameDayExams: PlannedExam[];
    groupLabel: string;
    roomKey: string;
    onChange: (roomKey: string) => void;
    disabled: boolean;
}

const RoomMatcher = ({
                         matching,
                         examFormat,
                         sameDayExams,
                         groupLabel,
                         roomKey,
                         onChange,
                         disabled
                     }: RoomMatcherProps) => {
    const [search, setSearch] = useState("");

    const [otherCampuses, setOtherCampuses] =
        useState(false);

    const [includeSmallRooms, setIncludeSmallRooms] =
        useState(false);

    if (matching.loading) {
        return (
            <p className="cal-note" role="status">
                Checking room availability and capacity…
            </p>
        );
    }

    if (matching.error) {
        return (
            <div className="cal-room-form">
                <p className="via-field-error" role="alert">
                    Room matching failed: {matching.error}
                </p>

                <button
                    type="button"
                    className="cal-link"
                    onClick={matching.refresh}
                    disabled={disabled}
                >
                    Retry
                </button>
            </div>
        );
    }

    if (!matching.data) {
        return (
            <p className="cal-note">
                Choose an exam and a date to match rooms.
            </p>
        );
    }

    const data = matching.data;

    const seats = requiredSeats(data);

    const preference =
        roomSizePreference(examFormat);

    const candidates =
        matchRooms(data, examFormat);

    const selected = candidates.find(
        item => String(item.room.id) === roomKey
    );

    const preferred = candidates.find(
        item =>
            item.available &&
            item.sameCampus &&
            item.enoughCapacity !== false
    );

    const term = search.trim().toLowerCase();

    const visible = candidates.filter(
        item =>
            String(item.room.id) === roomKey ||
            (
                (data.isVirtual || otherCampuses || item.sameCampus) &&

                (
                    data.isVirtual ||
                    includeSmallRooms ||
                    item.enoughCapacity !== false
                ) &&

                `${item.room.name} ${item.room.campus}`
                    .toLowerCase()
                    .includes(term)
            )
    );

    const selectableCount =
        visible.filter(item => item.available).length;

    return (
        <div
            className="cal-room-form"
            role="group"
            aria-label="Match exam to room"
        >
            <strong>Match exam to room</strong>

            {data.isVirtual && (
                <p className="cal-note">
                    This exam is online, so it does not need a room.
                    You can leave the room empty.
                </p>
            )}
            
            <p className="cal-note">
                Exam campus: {data.campus}
            </p>

            <p className="cal-note">
                {data.registeredStudentCount} imported
                student registration(s) (distinct students).{" "}

                {data.reportedRegistrationCount} reported
                registrations in the planning export.
            </p>

            <p className="cal-note">
                {
                    seats === null
                        ? "Seat requirement unknown."
                        : `Estimated seats needed: ${seats}.`
                }

                {
                    data.assignedStudentCount !== null &&
                    data.assignedStudentCount > 0 &&
                    " Based on the existing session's assigned students."
                }
            </p>

            {
                groupLabel.trim() &&
                !data.assignedStudentCount && (
                    <p className="cal-note cal-warning">
                        No student allocation is recorded
                        for this group. The estimate uses
                        the whole exam.
                    </p>
                )
            }

            {preference === "large" && (
                <p className="cal-note">
                    Larger available rooms are preferred
                    for written exams.
                </p>
            )}

            {preference === "small" && (
                <p className="cal-note">
                    Smaller suitable rooms are preferred
                    for oral and project exams.
                </p>
            )}
            <p className="cal-note">
                Booked rooms can still be selected.
                You will see a warning.
            </p>

            {/* Room search */}
            <label className="cal-field">
                <span>Search rooms</span>
                <input
                    type="search"
                    value={search}
                    onChange={
                        event => setSearch(event.target.value)
                    }
                    placeholder="Search by room name or campus"
                    disabled={disabled}
                />
            </label>

            {/* Campus filter */}
            <label className="cal-note">
                <input
                    type="checkbox"
                    checked={otherCampuses}
                    disabled={disabled}
                    onChange={
                        event => setOtherCampuses(
                            event.target.checked
                        )
                    }
                />
                {" "}Include other campuses
            </label>

            {/* Capacity filter */}
            <label className="cal-note">
                <input
                    type="checkbox"
                    checked={includeSmallRooms}
                    disabled={disabled}
                    onChange={
                        event => setIncludeSmallRooms(
                            event.target.checked
                        )
                    }
                />
                {" "}Include rooms with insufficient seats
            </label>

            {/* Room selection */}
            <label className="cal-field">
                <span>Room</span>
                <select
                    value={roomKey}
                    onChange={
                        event => onChange(event.target.value)
                    }
                    disabled={disabled}
                >
                    <option value="">
                        {
                            data.isVirtual
                                ? "No room"
                                : visible.length === 0
                                    ? "No rooms match"
                                    : "Choose a room"
                        }
                    </option>

                    {roomKey && !selected && (
                        <option value={roomKey} disabled>
                            Selected room is no longer
                            available in the room list
                        </option>
                    )}

                    {visible.map(item => (
                        <option
                            key={item.room.id}
                            value={String(item.room.id)}
                        >
                            {item.room.name}
                            {" · "}
                            {item.room.campus}
                            {" · "}
                            {item.room.capacity} seats

                            {
                                item.room.id === preferred?.room.id
                                    ? " — preferred"
                                    : ""
                            }

                            {
                                !item.available
                                    ? " — booked"
                                    : ""
                            }

                            {
                                item.enoughCapacity === false
                                    ? " — too small"
                                    : ""
                            }
                        </option>
                    ))}
                </select>
            </label>

            <p className="cal-note" role="status">
                {selectableCount} free room(s) on this date.
            </p>


            {
                selected &&
                roomWarnings(selected, data, sameDayExams).map(warning => (
                    <p
                        key={warning}
                        className="cal-note cal-warning"
                    >
                        {warning}
                    </p>
                ))
            }

            <button
                type="button"
                className="cal-link"
                onClick={matching.refresh}
                disabled={disabled}
            >
                Refresh availability
            </button>
        </div>
    );
};

export default RoomMatcher;