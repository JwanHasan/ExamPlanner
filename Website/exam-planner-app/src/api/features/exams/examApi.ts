import api from "../../axiosInstance.ts";
import type { Exam } from "./examTypes";

export const getExams = async (): Promise<Exam[]> => (await api.get<Exam[]>("/exams")).data;
