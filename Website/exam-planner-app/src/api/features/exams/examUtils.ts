import type { Exam, ExamGroup } from "./examTypes";

export const examTitle = (exam: Exam): string => exam.courseName || exam.name;

export const examLabel = (exam: Exam): string => `${exam.nickname} – ${examTitle(exam)}`;

export const sortExamsByNickname = (exams: Exam[]): Exam[] =>
    [...exams].sort((a, b) => a.nickname.localeCompare(b.nickname) || a.name.localeCompare(b.name));

export const matchesSearch = (exam: Exam, search: string): boolean => {
    const words = search.toLowerCase().split(/\s+/).filter(Boolean);
    const text = `${exam.nickname} ${exam.courseCode} ${exam.courseName} ${exam.name} ${exam.city}`.toLowerCase();
    return words.every(word => text.includes(word));
};

export const groupByCity = (exams: Exam[], firstCity?: string): ExamGroup[] => {
    const groups = new Map<string, Exam[]>();
    for (const exam of exams) {
        const city = exam.city || "No campus";
        groups.set(city, [...(groups.get(city) ?? []), exam]);
    }
    return [...groups.entries()]
        .map(([city, items]) => ({ city, exams: items }))
        .sort((a, b) => Number(b.city === firstCity) - Number(a.city === firstCity) || a.city.localeCompare(b.city));
};
