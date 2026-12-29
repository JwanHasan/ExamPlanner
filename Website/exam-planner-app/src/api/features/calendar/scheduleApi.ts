import axios from "axios";
import api from "../../axiosInstance.ts";
import type { CreateScheduleRequest, ExamSession, Schedule, ScheduleSummary, SessionRequest, UpdateSessionRequest } from "./calendarTypes";

export const getSchedules = async (): Promise<ScheduleSummary[]> =>
    (await api.get<ScheduleSummary[]>("/schedules")).data;

export const getSchedule = async (scheduleId: number): Promise<Schedule> =>
    (await api.get<Schedule>(`/schedules/${scheduleId}`)).data;

export const createSchedule = async (request: CreateScheduleRequest): Promise<Schedule> =>
    (await api.post<Schedule>("/schedules", request)).data;

export const addSession = async (scheduleId: number, request: SessionRequest): Promise<ExamSession> =>
    (await api.post<ExamSession>(`/schedules/${scheduleId}/sessions`, request)).data;

export const updateSession = async (scheduleId: number, sessionId: number, request: UpdateSessionRequest): Promise<ExamSession> =>
    (await api.patch<ExamSession>(`/schedules/${scheduleId}/sessions/${sessionId}`, request)).data;

export const deleteSession = async (scheduleId: number, sessionId: number): Promise<void> => {
    await api.delete(`/schedules/${scheduleId}/sessions/${sessionId}`);
};

/** The anonymized Excel file of a plan, with the file name the API gives it. */
export const exportSchedule = async (scheduleId: number): Promise<{ blob: Blob; fileName: string }> => {
    try {
        const response = await api.get<Blob>(`/schedules/${scheduleId}/export`, {
            params: { format: "xlsx" },
            responseType: "blob"
        });
        const disposition = String(response.headers["content-disposition"] ?? "");

        return {
            blob: response.data,
            fileName: /filename="([^"]+)"/.exec(disposition)?.[1] ?? "exam-schedule-anonymized.xlsx"
        };
    } catch (error) {
        // An error also arrives as a file here. Read it, so its message can be shown like any other.
        if (axios.isAxiosError(error) && error.response?.data instanceof Blob) {
            const text = await error.response.data.text();
            try {
                error.response.data = JSON.parse(text);
            } catch {
                error.response.data = text;
            }
        }
        throw error;
    }
};

export const isSessionChanged = (error: unknown): boolean =>
    axios.isAxiosError(error) && (error.response?.data as { code?: unknown } | undefined)?.code === "SESSION_CHANGED";
