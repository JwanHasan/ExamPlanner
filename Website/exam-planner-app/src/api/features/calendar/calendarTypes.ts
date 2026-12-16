export interface PlannedExam {
    id: number;
    examId: number;
    planningElementId: string;
    date: string;
    startTime: string;
    endTime: string;
    groupLabel: string;
    rowVersion: string;
    nickname: string;
    courseCode: string;
    courseName: string;
    roomId: number | null;
    roomName: string | null;
    campus: string;
    teachers: SessionTeacher[];
    note: string;
}

export interface SessionTeacher {
    id: number;
    name: string;
}

export interface ExamInput {
    id?: number;
    planningElementId: string;
    date: string;
    startTime: string;
    endTime: string;
    roomId: number | null; // null: an online exam without a room
    groupLabel: string;
    teacherIds: number[];
    rowVersion?: string;
}

//API

export interface ExamSession {
    id: number;
    examId: number;
    planningElementId: string;
    examDate: string;
    sessionType: string;
    locked: boolean;
    note: string;
    startTime: string | null;
    endTime: string | null;
    groupLabel: string;
    rowVersion: string;
    nickname: string;
    courseId: number;
    courseCode: string;
    courseName: string;
    roomId: number | null;
    roomName: string | null;
    campusId: number;
    campus: string;
    teachers: SessionTeacher[];
}

export interface ScheduleSummary {
    id: number;
    name: string;
    approved: boolean;
    version: number;
    firstDay: string | null;
    lastDay: string | null;
}

export interface Schedule extends ScheduleSummary {
    sessions: ExamSession[];
    unplacedExams: number[];
}

export interface CreateScheduleRequest {
    name: string;

    examDays: {
        date: string;
        type: "Ordinary";
        usable: boolean;
    }[];
}

export interface SessionRequest {
    planningElementId: string;
    examDate: string;
    startTime: string;
    endTime: string;
    roomId: number | null;
    groupLabel: string;
    teacherIds: number[];
}

export interface UpdateSessionRequest
    extends Partial<SessionRequest> {
    removeRoom?: boolean;
    rowVersion?: string;
}

//Calendar
export interface ExamMonth {
    name: string;
    index: number;
}

export interface CalendarDay {
    date: string;
    day: number;
    isWeekend: boolean;
}

export interface CalendarWeek {
    number: number;
    days: (CalendarDay | null)[];
}