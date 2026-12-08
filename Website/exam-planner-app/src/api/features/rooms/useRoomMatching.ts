import { useEffect, useState } from "react";
import {
    getErrorMessage
} from "../../errorHandler.ts";
import {
    getRoomMatching
} from "./roomApi.ts";
import type {
    RoomMatchingData
} from "./roomTypes.ts";

interface MatchingResult {
    key: string;
    data: RoomMatchingData | null;
    error: string | null;
}

export const useRoomMatching = (
    planningElementId: string,
    date: string,
    excludeSessionId?: number
) => {
    const [revision, setRevision] = useState(0);

    const [result, setResult] =
        useState<MatchingResult | null>(null);

    const key = planningElementId && date
        ? JSON.stringify([
            planningElementId,
            date,
            excludeSessionId,
            revision
        ])
        : null;

    useEffect(() => {
        if (key === null) {
            return;
        }

        let cancelled = false;

        getRoomMatching({
            planningElementId,
            date,
            excludeSessionId
        })
            .then(data => {
                if (!cancelled) {
                    setResult({
                        key,
                        data,
                        error: null
                    });
                }
            })
            .catch(error => {
                if (!cancelled) {
                    setResult({
                        key,
                        data: null,
                        error: getErrorMessage(error)
                    });
                }
            });

        return () => {
            cancelled = true;
        };
    }, [
        key,
        planningElementId,
        date,
        excludeSessionId
    ]);

    const current =
        key !== null && result?.key === key
            ? result
            : null;

    return {
        data: current?.data ?? null,

        loading:
            key !== null && current === null,

        error: current?.error ?? null,

        refresh: () =>
            setRevision(value => value + 1)
    };
};