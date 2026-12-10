import api from "../../axiosInstance.ts";
import type {
    AvailableRoom,
    AvailableRoomQuery,
    Campus,
    CreateRoomRequest,
    Room,
    RoomMatchingData,
    RoomMatchingQuery
} from "./roomTypes.ts";

export const getAvailableRooms = async (
    query: AvailableRoomQuery = {}
): Promise<AvailableRoom[]> =>
    (
        await api.get<AvailableRoom[]>(
            "/rooms/available",
            { params: query }
        )
    ).data;

export const getRooms = async (): Promise<Room[]> =>
    (await api.get<Room[]>("/rooms")).data;

export const createRoom = async (
    request: CreateRoomRequest
): Promise<Room> =>
    (await api.post<Room>("/rooms", request)).data;

export const getCampuses = async (): Promise<Campus[]> =>
    (await api.get<Campus[]>("/campuses")).data;

export const getRoomMatching = async (
    query: RoomMatchingQuery
): Promise<RoomMatchingData> =>
    (
        await api.get<RoomMatchingData>(
            "/rooms/matching",
            { params: query }
        )
    ).data;