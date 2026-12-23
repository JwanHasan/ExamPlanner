// The four things about an exam that the priority order needs and the import does not know.
// null means "not set yet".
export interface PriorityFacts {
    coTaught: boolean | null;
    smallSemester: boolean | null;
    graduatingStudents: boolean | null;
    largeClass: boolean | null;
}

// One exam in the priority order: tier 1 is planned first, tier 9 last.
export interface ExamPriority {
    planningElementId: string;
    nickname: string;
    courseCode: string;
    courseName: string;
    city: string;
    tier: number;
    reason: string;
    studentCount: number;
    clashCount: number;
    planned: boolean;
    notes: string[];
    facts: PriorityFacts;
}

export interface PriorityGroup {
    tier: number;
    exams: ExamPriority[];
}
