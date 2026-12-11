import type {CalendarDay, CalendarWeek, ExamMonth, ExamSession, PlannedExam} from "./calendarTypes";

export const EXAM_MONTHS: ExamMonth[] = [
    { name: "January", index: 0 },
    { name: "February", index: 1 },
    { name: "June", index: 5 },
    { name: "August", index: 7 }
];

export const WEEKDAYS = [
    "Mon",
    "Tue",
    "Wed",
    "Thu",
    "Fri",
    "Sat",
    "Sun"
];

const DAY_NAMES = [
    "Monday",
    "Tuesday",
    "Wednesday",
    "Thursday",
    "Friday",
    "Saturday",
    "Sunday"
];

const MONTH_NAMES = [
    "January",
    "February",
    "March",
    "April",
    "May",
    "June",
    "July",
    "August",
    "September",
    "October",
    "November",
    "December"
];

const pad = (value: number) =>
    String(value).padStart(2, "0");

//Dates
export const toIsoDate = (
    year: number,
    month: number,
    day: number
): string =>
    `${year}-${pad(month + 1)}-${pad(day)}`;

const fromIsoDate = (date: string): Date => {
    const [year, month, day] =
        date.split("-").map(Number);

    return new Date(
        year,
        month - 1,
        day
    );
};

const weekdayOf = (date: Date): number =>
    (date.getDay() + 6) % 7;

export const isWeekend = (date: string): boolean =>
    weekdayOf(fromIsoDate(date)) >= 5;

const isoWeek = (
    year: number,
    month: number,
    day: number
): number => {
    const date = new Date(
        Date.UTC(year, month, day)
    );

    date.setUTCDate(
        date.getUTCDate() +
        4 -
        (date.getUTCDay() || 7)
    );

    const yearStart = Date.UTC(
        date.getUTCFullYear(),
        0,
        1
    );

    return Math.ceil(
        (
            (date.getTime() - yearStart) /
            86400000 +
            1
        ) / 7
    );
};

export const monthBounds = (
    year: number,
    month: number
) => ({
    first: toIsoDate(year, month, 1),

    last: toIsoDate(
        year,
        month,
        new Date(year, month + 1, 0).getDate()
    )
});

export const formatLongDate = (
    date: string
): string => {
    const value = fromIsoDate(date);

    return (
        `${DAY_NAMES[weekdayOf(value)]} ` +
        `${value.getDate()} ` +
        `${MONTH_NAMES[value.getMonth()]} ` +
        `${value.getFullYear()}`
    );
};

export const formatShortDate = (
    date: string
): string => {
    const value = fromIsoDate(date);

    return (
        `${WEEKDAYS[weekdayOf(value)]} ` +
        `${value.getDate()} ` +
        `${MONTH_NAMES[value.getMonth()].slice(0, 3)}`
    );
};

//Month grid
export const buildMonth = (
    year: number,
    month: number
): CalendarWeek[] => {
    const offset = weekdayOf(
        new Date(year, month, 1)
    );

    const daysInMonth = new Date(
        year,
        month + 1,
        0
    ).getDate();

    const cells: (CalendarDay | null)[] =
        Array.from(
            { length: offset },
            () => null
        );

    for (let day = 1; day <= daysInMonth; day++) {
        cells.push({
            date: toIsoDate(year, month, day),
            day,
            isWeekend: (offset + day - 1) % 7 >= 5
        });
    }

    while (cells.length % 7 !== 0) {
        cells.push(null);
    }

    const weeks: CalendarWeek[] = [];

    for (
        let start = 0;
        start < cells.length;
        start += 7
    ) {
        const days = cells.slice(start, start + 7);

        const firstDay =
            days.find(day => day !== null)!;

        weeks.push({
            number: isoWeek(
                year,
                month,
                firstDay.day
            ),
            days
        });
    }

    return weeks;
};

//Exam months

export const upcomingExamMonth = (today: Date) => {
    const position = EXAM_MONTHS.findIndex(
        month => month.index >= today.getMonth()
    );

    return position >= 0
        ? {
            year: today.getFullYear(),
            position
        }
        : {
            year: today.getFullYear() + 1,
            position: 0
        };
};

export const stepExamMonth = (
    year: number,
    position: number,
    step: number
) => {
    const total =
        year * EXAM_MONTHS.length +
        position +
        step;

    return {
        year: Math.floor(total / EXAM_MONTHS.length),
        position: total % EXAM_MONTHS.length
    };
};

export const weekdaysOf = (
    year: number,
    month: number
): string[] =>
    buildMonth(year, month)
        .flatMap(week => week.days)
        .filter(
            (day): day is CalendarDay =>
                day !== null && !day.isWeekend
        )
        .map(day => day.date);

export const planNameFor = (
    monthName: string,
    year: number
): string =>
    `${monthName} ${year} Exam Plan`;

//Exams
export const toApiTime = (time: string): string =>
    time.length === 5
        ? `${time}:00`
        : time;

const fromApiTime = (
    time: string | null
): string =>
    time?.slice(0, 5) ?? "";

export const toExam = (
    session: ExamSession
): PlannedExam => ({
    id: session.id,
    examId: session.examId,
    planningElementId: session.planningElementId,
    date: session.examDate,

    startTime: fromApiTime(session.startTime),
    endTime: fromApiTime(session.endTime),

    groupLabel: session.groupLabel,
    rowVersion: session.rowVersion,
    nickname: session.nickname,
    courseCode: session.courseCode,
    courseName: session.courseName,
    roomId: session.roomId,
    roomName: session.roomName,
    campus: session.campus,
    teachers: session.teachers ?? [],
    note: session.note ?? ""
});

export const examTime = (
    exam: PlannedExam
): string =>
    exam.startTime && exam.endTime
        ? `${exam.startTime}–${exam.endTime}`
        : "Whole day / time not assigned";

export const examPlace = (
    exam: PlannedExam
): string =>
    exam.roomName
        ? `Room ${exam.roomName}${
            exam.campus
                ? ` (${exam.campus})`
                : ""
        }`
        : "No room";

export const examDetails = (exam: PlannedExam): string =>
    [examTime(exam), examPlace(exam), exam.groupLabel, exam.teachers.map(teacher => teacher.name).join(", ")].filter(Boolean).join(" · ");

export const examsAtTheSameTime = (
    exams: PlannedExam[],
    date: string,
    start: string,
    end: string,
    skipId?: number
): PlannedExam[] =>
    exams.filter(
        item =>
            item.id !== skipId &&
            item.date === date &&
            (
                !item.startTime ||
                !item.endTime ||
                !start ||
                !end ||
                (
                    item.startTime < end &&
                    start < item.endTime
                )
            )
    );

export const sortExams = (
    exams: PlannedExam[]
): PlannedExam[] =>
    [...exams].sort(
        (a, b) =>
            a.date.localeCompare(b.date) ||
            a.startTime.localeCompare(b.startTime) ||
            a.nickname.localeCompare(b.nickname)
    );