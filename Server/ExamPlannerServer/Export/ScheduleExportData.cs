namespace ExamPlannerServer.Export;

// What goes into the exported workbook. There is deliberately no field for a student, a teacher's full
// name or a note: whatever is not here cannot end up in the file.
public sealed record ScheduleExportData(
    string Season,                    // "V25", the sheet name
    IReadOnlyList<DateOnly> ExamDays,
    IReadOnlyList<DateOnly> ReExamDays,
    IReadOnlySet<DateOnly> ClosedDays, // exam days of the plan that are marked as not usable
    IReadOnlyList<ScheduleExportRow> Rows);

// One planning element. A null is something the system does not know: the cell stays empty and turns blue,
// as in the planners' own sheet, so they can see what is left to fill in. "-" means "nothing to fill in".
public sealed record ScheduleExportRow(
    string Prefix,
    int? Semester,
    string CourseCode,
    string Name,
    string Nickname,
    string? Holds,
    int Ects,
    string StudentCounts,
    DateOnly StartDate,
    DateOnly EndDate,
    string ActivityOffering,
    string GradingScale,
    string Assessment,
    string? ExamForm,
    string? CoTaught,
    string? Duration,
    string Note,
    string PlanningNote,
    string? Teachers,
    string City,
    string? HandIn,
    IReadOnlyDictionary<DateOnly, string> Days);
