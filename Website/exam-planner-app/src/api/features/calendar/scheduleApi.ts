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

export const isSessionChanged = (error: unknown): boolean =>
    axios.isAxiosError(error) && (error.response?.data as { code?: unknown } | undefined)?.code === "SESSION_CHANGED";
