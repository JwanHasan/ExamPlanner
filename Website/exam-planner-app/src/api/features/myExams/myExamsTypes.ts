// ---------- API (API_CONTRACT.md 8.3) ----------

export interface MyExam {
    sessionId: number;
    scheduleId: number;
    planName: string;
    planApproved: boolean;
    examDate: string;
    startTime: string | null;
    endTime: string | null;
    groupLabel: string;
    planningElementId: string;
    nickname: string;
    courseCode: string;
    courseName: string;
    roomName: string | null;
    campus: string;
}

// ---------- Calendar ----------

export interface MonthPlan {
    name: string;
    approved: boolean;
}

export interface ExamMonthPosition {
    year: number;
    position: number;
}

export interface MonthWithExams extends ExamMonthPosition {
    label: string;
    count: number;
}
