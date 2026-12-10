import { useEffect, useState } from "react";
import { getErrorMessage } from "../../errorHandler.ts";
import { getOverlaps, previewOverlaps } from "./overlapApi.ts";
import type { Overlap, OverlapPreviewRequest } from "./overlapTypes.ts";

const NONE: Overlap[] = [];

// The overlaps of the saved plan. "version" changes whenever an exam changes, which fetches them again.
// Pass planId null to ask for nothing (no plan, or the user is not a planner).
export const useOverlaps = (planId: number | null, version: string) => {
    const [result, setResult] = useState<{ planId: number; overlaps: Overlap[]; error: string | null } | null>(null);

    useEffect(() => {
        if (planId === null) return;
        let cancelled = false;
        getOverlaps(planId)
            .then(overlaps => {
                if (!cancelled) setResult({ planId, overlaps, error: null });
            })
            .catch(err => {
                if (!cancelled) setResult({ planId, overlaps: NONE, error: getErrorMessage(err) });
            });
        return () => {
            cancelled = true;
        };
    }, [planId, version]);

    const current = result !== null && result.planId === planId ? result : null;
    return { overlaps: current?.overlaps ?? NONE, error: current?.error ?? null };
};

// What the booking in the form would overlap with. Waits until the user pauses before asking.
export const useOverlapPreview = (planId: number, request: OverlapPreviewRequest | null) => {
    const key = request ? JSON.stringify(request) : "";
    const [result, setResult] = useState<{ key: string; overlaps: Overlap[]; failed: boolean } | null>(null);

    useEffect(() => {
        if (!key) return;
        let cancelled = false;
        const timer = window.setTimeout(() => {
            previewOverlaps(planId, JSON.parse(key) as OverlapPreviewRequest)
                .then(overlaps => {
                    if (!cancelled) setResult({ key, overlaps, failed: false });
                })
                .catch(() => {
                    if (!cancelled) setResult({ key, overlaps: NONE, failed: true });
                });
        }, 300);
        return () => {
            cancelled = true;
            window.clearTimeout(timer);
        };
    }, [planId, key]);

    const current = key && result?.key === key ? result : null;
    return { overlaps: current?.overlaps ?? NONE, failed: current?.failed ?? false };
};
