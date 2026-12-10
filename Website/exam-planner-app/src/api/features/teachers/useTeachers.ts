import { useEffect, useState } from "react";
import { getErrorMessage } from "../../errorHandler.ts";
import { createTeacher, getTeachers } from "./teacherApi.ts";
import type { Teacher } from "./teacherApi.ts";

const byName = (a: Teacher, b: Teacher) => a.name.localeCompare(b.name);

// Only planners may list teachers, so nothing is fetched for anybody else.
export const useTeachers = (enabled: boolean) => {
    const [teachers, setTeachers] = useState<Teacher[]>([]);
    const [error, setError] = useState<string | null>(null);

    useEffect(() => {
        if (!enabled) return;
        let cancelled = false;
        getTeachers()
            .then(result => {
                if (!cancelled) setTeachers([...result].sort(byName));
            })
            .catch(err => {
                if (!cancelled) setError(getErrorMessage(err));
            });
        return () => {
            cancelled = true;
        };
    }, [enabled]);

    const addTeacher = async (name: string, email: string): Promise<Teacher> => {
        const teacher = await createTeacher(name, email);
        setTeachers(current => [...current, teacher].sort(byName));
        return teacher;
    };

    return { teachers, error, addTeacher };
};
