export interface ExamClass {
    id: number;
    classCode: string;
}

// ---------- API (API_CONTRACT.md section 9) ----------

export interface Exam {
    id: number | null;
    gradingScale: string;
    examinerType: string;
    examFormat: string;
    prerequisites: string;
    duration: string;
    planningResponsible: string;
    city: string;
    remarks: string;
    priority: number;
    classes: ExamClass[];
    planningElementId: string;
    nickname: string;
    name: string;
    courseId: number;
    courseCode: string;
    courseName: string;
    campusId: number;
    startDate: string;
    endDate: string;
}

export interface ExamGroup {
    city: string;
    exams: Exam[];
}
