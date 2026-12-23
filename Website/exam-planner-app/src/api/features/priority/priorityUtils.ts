import type { ExamPriority, PriorityFacts, PriorityGroup } from "./priorityTypes.ts";

// The PO's order for planning exam dates. The server ranks; these are only the names.
export const TIER_NAMES: Record<number, string> = {
    1: "Written exams",
    2: "GBT BPR1",
    3: "IT/SW BPR2",
    4: "GBT SEP projects",
    5: "Shared classes (samlæsninger)",
    6: "IT/SW on small semesters",
    7: "Classes with graduating students",
    8: "Classes with many students",
    9: "The rest"
};

export const tierName = (tier: number): string => TIER_NAMES[tier] ?? TIER_NAMES[9];

// The details a planner fills in, because the import cannot tell.
export const FACT_FIELDS: { key: keyof PriorityFacts; label: string }[] = [
    { key: "coTaught", label: "Shared class (samlæsning)" },
    { key: "smallSemester", label: "IT/SW small semester" },
    { key: "graduatingStudents", label: "Graduating students" },
    { key: "largeClass", label: "Many students" }
];

// The server keeps the order, so grouping keeps it too.
export const groupByTier = (exams: ExamPriority[]): PriorityGroup[] => {
    const groups = new Map<number, ExamPriority[]>();
    for (const exam of exams) groups.set(exam.tier, [...(groups.get(exam.tier) ?? []), exam]);
    return [...groups.entries()].map(([tier, items]) => ({ tier, exams: items })).sort((a, b) => a.tier - b.tier);
};

// Exams at the same campus that come before this one in the order and are not planned yet.
export const waitingBefore = (exam: ExamPriority | undefined, all: ExamPriority[]): ExamPriority[] =>
    exam
        ? all.filter(item => !item.planned && item.tier < exam.tier && item.city === exam.city)
        : [];

// True when a detail that could move the exam up the order has not been set.
export const hasUnsetDetails = (exam: ExamPriority): boolean =>
    exam.notes.some(note => note.endsWith("not confirmed."));
