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

//Matching an exam to a room
export interface RoomMatchingQuery {
    planningElementId: string;
    date: string;
    excludeSessionId?: number;
}

export interface RoomMatchingData {
    campusId: number;
    campus: string;
    isVirtual: boolean;
    registeredStudentCount: number;
    reportedRegistrationCount: number;
    assignedStudentCount: number | null;
    rooms: Room[];
    availableRoomIds: number[];
}