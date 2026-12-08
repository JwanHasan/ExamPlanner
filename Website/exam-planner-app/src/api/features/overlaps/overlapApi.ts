import api from "../../axiosInstance.ts";
import type { Overlap, OverlapPreviewRequest } from "./overlapTypes.ts";

export const getOverlaps = async (scheduleId: number): Promise<Overlap[]> =>
    (await api.get<Overlap[]>(`/schedules/${scheduleId}/overlaps`)).data;

export const previewOverlaps = async (scheduleId: number, request: OverlapPreviewRequest): Promise<Overlap[]> =>
    (await api.post<Overlap[]>(`/schedules/${scheduleId}/overlaps/preview`, request)).data;
