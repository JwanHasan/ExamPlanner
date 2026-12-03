import type { Room, RoomGroup } from "./roomTypes";

export const byCampusAndName = (a: Room, b: Room): number => a.campus.localeCompare(b.campus) || a.name.localeCompare(b.name);

export const groupByCampus = (rooms: Room[], firstCampus?: string): RoomGroup[] => {
    const groups = new Map<string, Room[]>();
    for (const room of rooms) {
        const campus = room.campus || "No campus";
        groups.set(campus, [...(groups.get(campus) ?? []), room]);
    }
    return [...groups.entries()]
        .map(([campus, items]) => ({ campus, rooms: items }))
        .sort((a, b) => Number(b.campus === firstCampus) - Number(a.campus === firstCampus) || a.campus.localeCompare(b.campus));
};
