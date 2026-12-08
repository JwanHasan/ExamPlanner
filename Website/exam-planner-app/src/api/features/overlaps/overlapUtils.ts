import type { Overlap } from "./overlapTypes.ts";

const count = (amount: number, word: string) => `${amount} ${word}${amount === 1 ? "" : "s"}`;

// One person is named; several are counted. For example "STU-0002" or "28 students and 1 teacher".
export const whoOverlaps = ({ students, teachers }: Overlap): string => {
    const people = [...students, ...teachers];
    if (people.length === 1) return people[0].name;
    return [
        students.length > 0 ? count(students.length, "student") : "",
        teachers.length > 0 ? count(teachers.length, "teacher") : ""
    ].filter(Boolean).join(" and ");
};

export const countByDate = (overlaps: Overlap[]): Map<string, number> =>
    overlaps.reduce(
        (counts, overlap) => counts.set(overlap.date, (counts.get(overlap.date) ?? 0) + 1),
        new Map<string, number>());

export const overlapKey = (overlap: Overlap): string =>
    `${overlap.date}:${overlap.sessions.map(session => session.sessionId).join("-")}`;
