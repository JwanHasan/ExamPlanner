// Overlap flags: who is booked more than once on a day. Information only, saving is never blocked.

export interface OverlapSession {
    sessionId: number; // 0 is the exam being edited, not saved yet
    nickname: string;
    startTime: string | null;
    endTime: string | null;
    campus: string;
}

export interface OverlapPerson {
    id: number;
    name: string;
}

export interface Overlap {
    date: string;
    timesOverlap: boolean;
    uncertain: boolean;
    sessions: OverlapSession[];
    students: OverlapPerson[];
    teachers: OverlapPerson[];
}

export interface OverlapPreviewRequest {
    sessionId?: number;
    planningElementId: string;
    examDate: string;
    startTime: string;
    endTime: string;
    teacherIds: number[];
}
