import { EXAM_MONTHS, sortExams, toIsoDate } from "../calendar/calendarUtils";
import type { PlannedExam } from "../calendar/calendarTypes";
import type { ExamMonthPosition, MonthPlan, MonthWithExams, MyExam } from "./myExamsTypes";

const time = (value: string | null): string => value?.slice(0, 5) ?? "";

const monthPrefix = (year: number, month: number): string => toIsoDate(year, month, 1).slice(0, 7);

const positionOf = (date: string): ExamMonthPosition | null => {
    const [year, month] = date.split("-").map(Number);
    const position = EXAM_MONTHS.findIndex(item => item.index === month - 1);
    return position < 0 ? null : { year, position };
};

export const toPlannedExam = (exam: MyExam): PlannedExam => ({
    id: exam.sessionId,
    examId: 0,
    planningElementId: exam.planningElementId,
    date: exam.examDate,
    startTime: time(exam.startTime),
    endTime: time(exam.endTime),
    groupLabel: exam.groupLabel,
    rowVersion: "",
    nickname: exam.nickname,
    courseCode: exam.courseCode,
    courseName: exam.courseName,
    roomId: null,
    roomName: exam.roomName,
    campus: exam.campus,
    teachers: [],
    note: ""
});

export const examsInMonth = (exams: MyExam[], year: number, month: number): PlannedExam[] =>
    sortExams(exams.filter(exam => exam.examDate.startsWith(monthPrefix(year, month))).map(toPlannedExam));

export const planOfMonth = (exams: MyExam[], year: number, month: number): MonthPlan | null => {
    const exam = exams.find(item => item.examDate.startsWith(monthPrefix(year, month)));
    return exam ? { name: exam.planName, approved: exam.planApproved } : null;
};

export const nextExamMonth = (exams: MyExam[], today: Date): ExamMonthPosition | null => {
    const todayIso = toIsoDate(today.getFullYear(), today.getMonth(), today.getDate());
    const next = exams.find(exam => exam.examDate >= todayIso && positionOf(exam.examDate) !== null);
    return next ? positionOf(next.examDate) : null;
};

export const monthsWithExams = (exams: MyExam[]): MonthWithExams[] => {
    const months = new Map<string, MonthWithExams>();
    for (const exam of exams) {
        const at = positionOf(exam.examDate);
        if (!at) continue;
        const key = exam.examDate.slice(0, 7);
        const month = months.get(key) ?? { ...at, label: `${EXAM_MONTHS[at.position].name} ${at.year}`, count: 0 };
        months.set(key, { ...month, count: month.count + 1 });
    }
    return [...months.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([, month]) => month);
};
