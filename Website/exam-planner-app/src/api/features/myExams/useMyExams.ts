import { useEffect, useState } from "react";
import { getMyExams } from "./myExamsApi";
import type { MyExam } from "./myExamsTypes";
import { getErrorMessage } from "../../errorHandler.ts";

export const useMyExams = () => {
    const [exams, setExams] = useState<MyExam[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    useEffect(() => {
        let cancelled = false;
        getMyExams()
            .then(result => {
                if (!cancelled) setExams(result);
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
