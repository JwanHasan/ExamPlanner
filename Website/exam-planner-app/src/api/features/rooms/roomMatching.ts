import {examTime} from "../calendar/calendarUtils.ts";
import type {PlannedExam} from "../calendar/calendarTypes.ts";
import type {
    Room,
    RoomMatchingData
} from "./roomTypes.ts";

export interface RoomCandidate {
    room: Room;
    available: boolean;
    sameCampus: boolean;
    enoughCapacity: boolean | null;
}

export const requiredSeats = (
    data: RoomMatchingData
): number | null => {
    if (
        data.assignedStudentCount !== null &&
        data.assignedStudentCount > 0
    ) {
        return data.assignedStudentCount;
    }

    const count = Math.max(
        data.registeredStudentCount,
        data.reportedRegistrationCount
    );

    return count > 0 ? count : null;
};

export const roomSizePreference = (
    examFormat: string
): "large" | "small" | "none" => {
    const format = examFormat.toLowerCase();

    if (format.includes("written")) {
        return "large";
    }

    if (
        format.includes("oral") ||
        format.includes("project") ||
        /\bsep\b/.test(format)
    ) {
        return "small";
    }

    return "none";
};

export const matchRooms = (
    data: RoomMatchingData,
    examFormat: string
): RoomCandidate[] => {
    const availableIds = new Set(
        data.availableRoomIds
    );

    const seats = requiredSeats(data);

    const preference =
        roomSizePreference(examFormat);

    return data.rooms
        .map(room => ({
            room,

            available:
                availableIds.has(room.id),

            sameCampus:
                room.campusId === data.campusId,

            enoughCapacity:
                seats === null
                    ? null
                    : room.capacity >= seats
        }))
        .sort((a, b) => {
            const suitability =
                Number(b.available) -
                Number(a.available) ||

                Number(b.sameCampus) -
                Number(a.sameCampus) ||

                Number(b.enoughCapacity !== false) -
                Number(a.enoughCapacity !== false);

            if (suitability) {
                return suitability;
            }

            if (
                preference === "large" &&
                a.room.capacity !== b.room.capacity
            ) {
                return b.room.capacity - a.room.capacity;
            }

            if (
                preference === "small" &&
                a.room.capacity !== b.room.capacity
            ) {
                return a.room.capacity - b.room.capacity;
            }

            return (
                a.room.campus.localeCompare(
                    b.room.campus
                ) ||

                a.room.name.localeCompare(
                    b.room.name
                ) ||

                a.room.id - b.room.id
            );
        });
};

export const roomWarnings = (
    candidate: RoomCandidate,
    data: RoomMatchingData,
    sameDayExams: PlannedExam[]
): string[] => {
    const warnings: string[] = [];

    if (!candidate.available) {
        const bookings = sameDayExams
            .filter(exam => exam.roomId === candidate.room.id)
            .map(exam => `${examTime(exam)} for ${exam.nickname}`);

        warnings.push(
            bookings.length > 0
                ? `${candidate.room.name} is already booked on this date: ${bookings.join(", ")}.`
                : `${candidate.room.name} is already booked on this date.`
        );
    }

    //A virtual exam needs no seats and has no physical campus to match.
    if (data.isVirtual) {
        return warnings;
    }


    const seats = requiredSeats(data);

    if (!candidate.sameCampus) {
        warnings.push(
            `This room is in ${candidate.room.campus}, ` +
            `but the exam belongs to ${data.campus}.`
        );
    }

    if (seats === null) {
        warnings.push(
            "The student count is unknown. " +
            "Room capacity cannot be verified."
        );
    } else if (candidate.enoughCapacity === false) {
        warnings.push(
            `The room has ${candidate.room.capacity} seats, ` +
            `but the estimated requirement is ${seats}.`
        );
    }

    return warnings;
};