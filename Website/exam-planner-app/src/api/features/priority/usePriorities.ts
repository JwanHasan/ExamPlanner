import { useEffect, useState } from "react";
import { getErrorMessage } from "../../errorHandler.ts";
import { getExamPriorities, setPriorityFacts } from "./priorityApi.ts";
import type { ExamPriority, PriorityFacts } from "./priorityTypes.ts";

const NONE: ExamPriority[] = [];

// The priority order of all exams, for planners. "version" changes whenever the plan changes, which
// fetches the order again (an exam that has just been planned is marked as planned).
// Pass enabled false to ask for nothing (the user is not a planner).
export const usePriorities = (enabled: boolean, version: string) => {
    const [result, setResult] = useState<{ items: ExamPriority[]; error: string | null } | null>(null);
    const [reloads, setReloads] = useState(0);

    useEffect(() => {
        if (!enabled) return;
        let cancelled = false;
        getExamPriorities()
            .then(items => {
                if (!cancelled) setResult({ items, error: null });
            })
            .catch(err => {
                if (!cancelled) setResult({ items: NONE, error: getErrorMessage(err) });
            });
        return () => {
            cancelled = true;
        };
    }, [enabled, version, reloads]);

    const saveFacts = async (planningElementId: string, facts: PriorityFacts) => {
        await setPriorityFacts(planningElementId, facts);
        setReloads(count => count + 1);
    };

    return {
        items: enabled ? result?.items ?? NONE : NONE,
        loading: enabled && result === null,
        error: enabled ? result?.error ?? null : null,
        saveFacts
    };
};
