import { useEffect, useState } from "react";
import { createRoom, getCampuses, getRooms } from "./roomApi";
import type { Campus, CreateRoomRequest, Room } from "./roomTypes";
import { byCampusAndName } from "./roomUtils";
import { getErrorMessage } from "../../errorHandler.ts";

export const useRooms = () => {
    const [rooms, setRooms] = useState<Room[]>([]);
    const [campuses, setCampuses] = useState<Campus[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    useEffect(() => {
        let cancelled = false;
        Promise.all([getRooms(), getCampuses()])
            .then(([roomList, campusList]) => {
                if (cancelled) return;
                setRooms([...roomList].sort(byCampusAndName));
                setCampuses([...campusList].sort((a, b) => a.name.localeCompare(b.name)));
            })
            .catch(err => {
                if (!cancelled) setError(getErrorMessage(err));
            })
            .finally(() => {
                if (!cancelled) setLoading(false);
            });
        return () => {
            cancelled = true;
        };
    }, []);

    const addRoom = async (request: CreateRoomRequest): Promise<Room> => {
        const room = await createRoom(request);
        setRooms(current => [...current, room].sort(byCampusAndName));
        return room;
    };

    return { rooms, campuses, loading, error, addRoom };
};
