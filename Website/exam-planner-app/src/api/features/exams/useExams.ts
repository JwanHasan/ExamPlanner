import { useEffect, useState } from "react";
import { getExams } from "./examApi";
import type { Exam } from "./examTypes";
import { sortExamsByNickname } from "./examUtils";
import { getErrorMessage } from "../../errorHandler.ts";

export const useExams = () => {
    const [exams, setExams] = useState<Exam[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    useEffect(() => {
        let cancelled = false;
        getExams()
            .then(result => {
                if (!cancelled) setExams(sortExamsByNickname(result));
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

    return { exams, loading, error };
};
