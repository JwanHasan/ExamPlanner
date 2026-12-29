import api from "../../axiosInstance.ts";

export type Decision =
    "pending" |
    "approved" |
    "flagged";

export interface Flag {
    date: string;
    kind: "unavailable" | "preferAvoid";
    note: string;
}

export interface Review {
    teacherId: number | null;
    name: string;
    canLogin: boolean;
    status: Decision | "recheck";
    remarks: string;
    flags: Flag[];
    revision: string;
}

export interface Board {
    version: string;
    days: string[];
    rows: Review[];
}

export interface Submission {
    status: Decision;
    remarks: string;
    flags: Flag[];
    version: string;
    revision: string;
}

export const getReviews = async (
    id: number
): Promise<Board> =>
    (
        await api.get<Board>(
            `/schedules/${id}/reviews`
        )
    ).data;

export const saveReview = async (
    id: number,
    input: Submission
): Promise<Board> =>
    (
        await api.put<Board>(
            `/schedules/${id}/reviews/me`,
            input
        )
    ).data;