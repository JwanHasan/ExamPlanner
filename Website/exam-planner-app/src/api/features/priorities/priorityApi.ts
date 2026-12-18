import api from "../../axiosInstance.ts";

export interface PriorityFacts {
    coTaught: boolean | null;
    smallSemester: boolean | null;
    graduatingStudents: boolean | null;
    largeClass: boolean | null;
}

export interface PriorityItem {
    eventId: number;
    planningElementId: string;
    nickname: string;
    courseCode: string;
    courseName: string;
    priorityTier: number;
    reason: string;
    clashCount: number;
    studentCount: number;
    relatedEventIds: number[];
    dataWarnings: string[];
}

export interface ExamPriority {
    priority: PriorityItem;
    facts: PriorityFacts;
}

export const preparePriorities = async (
    scheduleId: number,
    planningElementIds: string[]
): Promise<ExamPriority[]> =>
    (
        await api.post<ExamPriority[]>(
            `/planning/schedules/${scheduleId}/priorities/prepare`,
            { planningElementIds }
        )
    ).data;

export const savePriorityFacts = async (
    eventId: number,
    facts: PriorityFacts
): Promise<void> => {
    await api.put(
        `/planning/events/${eventId}/priority-facts`,
        facts
    );
};