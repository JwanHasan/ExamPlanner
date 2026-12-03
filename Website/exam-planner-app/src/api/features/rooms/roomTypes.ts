export interface AvailableRoom {
    id: number;
    name: string;
    campus: string;
    capacity: number;
}

export interface AvailableRoomQuery {
    date?: string;
    campus?: string;
    search?: string;
}

// ---------- Rooms and campuses (API_CONTRACT.md sections 31 and 32) ----------

export interface Room {
    id: number;
    name: string;
    capacity: number;
    campusId: number;
    campus: string;
}

export interface CreateRoomRequest {
    name: string;
    capacity: number;
    campusId: number;
}

export interface Campus {
    id: number;
    name: string;
    isVirtual: boolean;
}

export interface RoomGroup {
    campus: string;
    rooms: Room[];
}
