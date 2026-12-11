import { useEffect, useState } from "react";
import {addSession, createSchedule, deleteSession, getSchedule, getSchedules, isSessionChanged, updateSession} from "./scheduleApi";
import type {ExamInput, PlannedExam, Schedule, ScheduleSummary} from "./calendarTypes";
import {sortExams, toApiTime, toExam, toIsoDate, weekdaysOf} from "./calendarUtils";
import {getErrorMessage} from "../../errorHandler.ts";
import {deleteNote, saveNote as storeNote} from "../access/accessApi.ts";

export const useExamPlan = (
    year: number,
    month: number
) => {
    const [summaries, setSummaries] =
        useState<ScheduleSummary[] | null>(null);

    const [plans, setPlans] =
        useState<Record<number, Schedule>>({});

    const [error, setError] =
        useState<string | null>(null);

    useEffect(() => {
        let cancelled = false;

        getSchedules()
            .then(result => {
                if (!cancelled) {
                    setSummaries(result);
                }
            })
            .catch(err => {
                if (!cancelled) {
                    setError(
                        getErrorMessage(err)
                    );
                }
            });

        return () => {
            cancelled = true;
        };
    }, []);

    const monthPrefix =
        toIsoDate(year, month, 1).slice(0, 7);

    const summary = (summaries ?? [])
        .filter(
            item => item.firstDay?.startsWith(monthPrefix)
        )
        .sort((a, b) => b.id - a.id)[0] ?? null;

    const summaryId = summary?.id ?? null;

    const plan =
        summaryId !== null
            ? plans[summaryId] ?? null
            : null;

    useEffect(() => {
        if (
            summaryId === null ||
            plans[summaryId]
        ) {
            return;
        }

        let cancelled = false;

        getSchedule(summaryId)
            .then(result => {
                if (!cancelled) {
                    setPlans(current => ({
                        ...current,
                        [result.id]: result
                    }));
                }
            })
            .catch(err => {
                if (!cancelled) {
                    setError(
                        getErrorMessage(err)
                    );
                }
            });

        return () => {
            cancelled = true;
        };
    }, [summaryId, plans]);

    const changePlan = (
        id: number,
        change: (current: Schedule) => Schedule
    ) =>
        setPlans(current =>
            current[id]
                ? {
                    ...current,
                    [id]: change(current[id])
                }
                : current
        );

    const createPlan = async (name: string) => {
        const created = await createSchedule({
            name,

            examDays: weekdaysOf(year, month).map(
                date => ({
                    date,
                    type: "Ordinary",
                    usable: true
                })
            )
        });

        const createdSummary: ScheduleSummary = {
            id: created.id,
            name: created.name,
            approved: created.approved,
            version: created.version,
            firstDay: created.firstDay,
            lastDay: created.lastDay
        };

        setPlans(current => ({
            ...current,
            [created.id]: created
        }));

        setSummaries(current => [
            ...(current ?? []),
            createdSummary
        ]);
    };

    const reloadPlan = async (id: number) => {
        const fresh = await getSchedule(id);

        setPlans(current => ({
            ...current,
            [fresh.id]: fresh
        }));
    };

    const sendExam = async (
        planId: number,
        exam: ExamInput
    ) => {
        const request = {
            planningElementId: exam.planningElementId,
            examDate: exam.date,
            roomId: exam.roomId,
            groupLabel: exam.groupLabel,
            teacherIds: exam.teacherIds
        };

        // New sessions currently require both times.

        if (exam.id === undefined) {
            return addSession(planId, {
                ...request,

                startTime: toApiTime(exam.startTime),

                endTime: toApiTime(exam.endTime)
            });
        }

        // Missing times on an existing session
        // are left unchanged by PATCH.

        const times =
            exam.startTime && exam.endTime
                ? {
                    startTime: toApiTime(exam.startTime),
                    endTime: toApiTime(exam.endTime)
                }
                : {};

        try {
            return await updateSession(
                planId,
                exam.id,
                {
                    ...request,
                    ...times,
                    removeRoom: exam.roomId === null,
                    rowVersion: exam.rowVersion
                }
            );
        } catch (error) {
            if (!isSessionChanged(error)) {
                throw error;
            }

            await reloadPlan(planId)
                .catch(() => undefined);

            throw new Error(
                "Someone else changed this exam in the meantime. " +
                "The plan has been reloaded: check the exam and save again.",
                { cause: error }
            );
        }
    };

    const saveExam = async (
        exam: ExamInput
    ): Promise<PlannedExam> => {
        if (!plan) {
            throw new Error(
                "Create the exam plan for this month first."
            );
        }

        const session = await sendExam(
            plan.id,
            exam
        );

        changePlan(plan.id, current => ({
            ...current,

            sessions: [
                ...current.sessions.filter(
                    item => item.id !== session.id
                ),
                session
            ]
        }));

        return toExam(session);
    };

    const saveNote = async (
        exam: PlannedExam,
        note: string
    ) => {
        if (!plan) {
            return;
        }

        if (note) {
            await storeNote(exam.planningElementId, note);
        } else {
            await deleteNote(exam.planningElementId);
        }

        changePlan(plan.id, current => ({
            ...current,

            sessions: current.sessions.map(
                item => item.examId === exam.examId
                    ? { ...item, note }
                    : item
            )
        }));
    };

    const removeExam = async (id: number) => {
        if (!plan) {
            return;
        }

        await deleteSession(plan.id, id);

        changePlan(plan.id, current => ({
            ...current,

            sessions: current.sessions.filter(
                item => item.id !== id
            )
        }));
    };

    return {
        plan,

        exams:
            plan
                ? sortExams(plan.sessions.map(toExam))
                : [],

        loading:
            !error &&
            (
                summaries === null ||
                (
                    summary !== null &&
                    plan === null
                )
            ),

        error,

        createPlan,
        saveExam,
        saveNote,
        removeExam
    };
};