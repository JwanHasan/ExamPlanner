import api from "../../axiosInstance.ts";
import type { ExamPriority, PriorityFacts } from "./priorityTypes.ts";

export const getExamPriorities = async (): Promise<ExamPriority[]> =>
    (await api.get<ExamPriority[]>("/exams/priority")).data;

export const setPriorityFacts = async (planningElementId: string, facts: PriorityFacts): Promise<void> => {
    await api.put(`/exams/${planningElementId}/priority-facts`, facts);
};
