import { useState } from "react";
import type { KeyboardEvent } from "react";
import { getErrorMessage } from "../../api/errorHandler.ts";
import type { Campus, CreateRoomRequest, Room } from "../../api/features/rooms/roomTypes.ts";

interface RoomFormProps {
    campuses: Campus[];
    defaultCampusId?: number;
    onAdd: (request: CreateRoomRequest) => Promise<Room>;
    onAdded: (room: Room) => void;
    onCancel: () => void;
}

const RoomForm = ({ campuses, defaultCampusId, onAdd, onAdded, onCancel }: RoomFormProps) => {
    const startCampus = campuses.find(campus => campus.id === defaultCampusId) ?? campuses[0];

    const [name, setName] = useState("");
    const [capacity, setCapacity] = useState("");
    const [campusKey, setCampusKey] = useState(startCampus ? String(startCampus.id) : "");
    const [saving, setSaving] = useState(false);
    const [problem, setProblem] = useState<string | null>(null);

    const save = async () => {
        const seats = Number(capacity);
        if (!name.trim() || !campusKey) return setProblem("Give the room a name and a campus.");
        if (!Number.isInteger(seats) || seats < 1) return setProblem("The capacity must be a whole number of at least 1.");

        setSaving(true);
        setProblem(null);
        try {
            onAdded(await onAdd({ name: name.trim(), capacity: seats, campusId: Number(campusKey) }));
        } catch (error) {
            setProblem(getErrorMessage(error));
            setSaving(false);
        }
    };

    const saveOnEnter = (event: KeyboardEvent<HTMLDivElement>) => {
        if (event.key !== "Enter") return;
        event.preventDefault();
        void save();
    };

    return (
        <div className="cal-room-form" role="group" aria-label="New room" onKeyDown={saveOnEnter}>
            <label className="cal-field">
                <span>Room name</span>
                <input type="text" placeholder="For example C05.16" value={name} onChange={event => setName(event.target.value)} />
            </label>
            <div className="cal-field-row">
                <label className="cal-field">
                    <span>Capacity</span>
                    <input type="number" inputMode="numeric" min="1" step="1" value={capacity} onChange={event => setCapacity(event.target.value)} />
                </label>
                <label className="cal-field">
                    <span>Campus</span>
                    <select value={campusKey} onChange={event => setCampusKey(event.target.value)} disabled={campuses.length === 0}>
                        {campuses.length === 0 && <option value="">No campuses yet</option>}
                        {campuses.map(campus => (
                            <option key={campus.id} value={String(campus.id)}>{campus.name}</option>
                        ))}
                    </select>
                </label>
            </div>
            {campuses.length === 0 && (
                <p className="cal-note">The campuses are made when the planning elements are imported.</p>
            )}

            {problem && <p className="via-field-error" role="alert">{problem}</p>}

            <div className="cal-room-actions">
                <button type="button" className="via-button-secondary via-button-small" onClick={onCancel} disabled={saving}>
                    Cancel
                </button>
                <button type="button" className="via-button via-button-small" onClick={() => void save()} disabled={saving || campuses.length === 0}>
                    {saving ? "Saving…" : "Save room"}
                </button>
            </div>
        </div>
    );
};

export default RoomForm;
