import api from "../../axiosInstance.ts";

export interface Teacher {
    id: number;
    name: string;
    email: string;
}

export const getTeachers = async (): Promise<Teacher[]> =>
    (await api.get<Teacher[]>("/teachers")).data;

export const createTeacher = async (name: string, email: string): Promise<Teacher> =>
    (await api.post<Teacher>("/teachers", { name, email })).data;
