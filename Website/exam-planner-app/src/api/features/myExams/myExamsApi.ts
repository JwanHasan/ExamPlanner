import api from "../../axiosInstance.ts";
import type { MyExam } from "./myExamsTypes";

export const getMyExams = async (): Promise<MyExam[]> =>
    (await api.get<MyExam[]>("/students/me/exams")).data;
