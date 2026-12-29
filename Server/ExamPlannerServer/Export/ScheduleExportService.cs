using System.Text.RegularExpressions;
using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Service;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Export;

public sealed record ExportedFile(string FileName, byte[] Content);

// Exports an exam plan as the planners' cross sheet ("Krydsark"), API_CONTRACT.md section 20.
//
// What the file says about people:
//  - students are only counted
//  - teachers are shown with their initials, as in the original, or as U01, U02, ... when those are not known
//  - notes are free text and can mention anybody, so the file only says that there is a note
//  - IdentityGuard checks the finished workbook, and nothing is handed out if it finds a name, email or student id
public sealed class ScheduleExportService(AppDbContext db)
{
    public async Task<ExportedFile> ExportAsync(int scheduleId, CancellationToken ct)
    {
        var data = await LoadAsync(scheduleId, ct);
        using var workbook = KrydsarkWorkbook.Build(data);

        var guard = await GuardAsync(ct);
        foreach (var sheet in workbook.Worksheets)
        foreach (var cell in sheet.CellsUsed())
            if (guard.Identifies(cell.GetString()))
                throw AnonymizationFailed(guard, sheet.Cell(1, cell.Address.ColumnNumber).GetString(),
                    sheet.Cell(cell.Address.RowNumber, KrydsarkWorkbook.NicknameColumn).GetString());

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new ExportedFile($"Krydsark - Eksamensplan {data.Season} (anonymiseret).xlsx", stream.ToArray());
    }

    // Says where the problem is, but never repeats the text itself: that is the sensitive part.
    private static ApiException AnonymizationFailed(IdentityGuard guard, string column, string nickname)
    {
        var exam = guard.Identifies(nickname) ? "one of the exams" : nickname;
        return new ApiException(StatusCodes.Status409Conflict, ErrorCodes.AnonymizationFailed,
            $"The plan was not exported, because \"{column}\" of {exam} contains a name, an email or a student id. " +
            "Correct the imported data and try again.");
    }

    // ---------- Which plans, days and exams ----------

    private async Task<ScheduleExportData> LoadAsync(int scheduleId, CancellationToken ct)
    {
        var plans = await db.Schedule.AsNoTracking()
            .Select(s => new { s.Id, FirstDay = s.ExamDays.Min(d => (DateTime?)d.Date), FirstSession = s.ExamSessions!.Min(x => (DateOnly?)x.Date) })
            .ToListAsync(ct);
        var months = plans.ToDictionary(p => p.Id, p => (p.FirstDay is DateTime day ? DateOnly.FromDateTime(day) : p.FirstSession) is { } first
            ? new DateOnly(first.Year, first.Month, 1)
            : (DateOnly?)null);

        if (!months.TryGetValue(scheduleId, out var month))
            throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.ScheduleNotFound, $"Exam plan {scheduleId} does not exist.");
        if (month is not { } own)
            throw new ApiException(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "This exam plan has no exam days yet, so there is nothing to export.");

        // The sheet covers a whole exam season, but the system has one plan per month. So the re-exam month is
        // added to the ordinary one, and the other way around: exporting either of them gives the same sheet.
        // Of several plans for that month the newest counts, which is also the one the calendar shows.
        var planIds = new List<int> { scheduleId };
        if (OtherMonthOfSeason(own) is { } other &&
            months.Where(m => m.Value == other).Select(m => (int?)m.Key).Max() is int otherId)
            planIds.Add(otherId);

        var days = (await db.ExamDay.AsNoTracking()
                .Where(d => planIds.Contains(d.ScheduleId))
                .Select(d => new { d.Date, d.ExamDayType, d.Usable })
                .ToListAsync(ct))
            .Select(d => new { Date = DateOnly.FromDateTime(d.Date), d.ExamDayType, d.Usable })
            .ToList();

        var sessions = await db.ExamSession.AsNoTracking()
            .Where(x => planIds.Contains(x.ScheduleId))
            .OrderBy(x => x.Date).ThenBy(x => x.StartTime).ThenBy(x => x.Id)
            .Select(x => new Session(
                x.AssessmentEvent.PlanningElementId, x.Date, x.StartTime, x.EndTime, x.Room!.Name, x.GroupLabel,
                x.TeacherAssignments!.Select(a => a.TeacherId).ToList()))
            .ToListAsync(ct);

        var reExamDates = days.Where(d => d.ExamDayType == ExamDayType.ReExam).Select(d => d.Date).ToHashSet();
        var allDates = days.Select(d => d.Date).Concat(sessions.Select(s => s.Date)).ToHashSet();
        bool IsReExam(DateOnly date) => date.Month is 2 or 8 || reExamDates.Contains(date);
        var examDays = WithWeekends(allDates.Where(d => !IsReExam(d)));
        var reExamDays = WithWeekends(allDates.Where(IsReExam));

        // Every exam in the plans, and the ones that end in this season but have no date yet.
        var seasonStart = OtherMonthOfSeason(own) is { } o && o < own ? o : own;
        var seasonEnd = (OtherMonthOfSeason(own) is { } p && p > own ? p : own).AddMonths(1);
        var plannedIds = sessions.Select(s => s.ElementId).Distinct().ToList();

        return new ScheduleExportData(
            SeasonOf(own),
            examDays,
            reExamDays,
            days.Where(d => !d.Usable).Select(d => d.Date).ToHashSet(),
            await RowsAsync(plannedIds, seasonStart, seasonEnd, sessions, examDays.Concat(reExamDays).ToHashSet(), ct));
    }

    // January + February and June + August are one season. Any other month stands alone.
    private static DateOnly? OtherMonthOfSeason(DateOnly month) => month.Month switch
    {
        1 => month.AddMonths(1),
        2 => month.AddMonths(-1),
        6 => month.AddMonths(2),
        8 => month.AddMonths(-2),
        _ => null
    };

    // Named after the semester the exams belong to: the exams of January 2026 end the winter semester of 2025, "V25".
    private static string SeasonOf(DateOnly month) => month.Month switch
    {
        <= 2 => $"V{month.AddYears(-1):yy}",
        >= 11 => $"V{month:yy}",
        _ => $"S{month:yy}"
    };

    // All days from the first to the last one of each month, so the weekends are shown as well.
    private static List<DateOnly> WithWeekends(IEnumerable<DateOnly> dates) =>
        dates.GroupBy(d => (d.Year, d.Month))
            .OrderBy(g => g.Key)
            .SelectMany(g => Enumerable.Range(g.Min().DayNumber, g.Max().DayNumber - g.Min().DayNumber + 1))
            .Select(DateOnly.FromDayNumber)
            .ToList();

    // ---------- The rows ----------

    private sealed record Session(
        Guid ElementId, DateOnly Date, TimeOnly? Start, TimeOnly? End, string? Room, string GroupLabel, List<int> TeacherIds);

    private async Task<List<ScheduleExportRow>> RowsAsync(
        List<Guid> plannedIds, DateOnly seasonStart, DateOnly seasonEnd, List<Session> sessions, HashSet<DateOnly> shownDays, CancellationToken ct)
    {
        var chosen = db.PlanningEducationElement.AsNoTracking()
            .Where(e => plannedIds.Contains(e.Id) || (e.EndDate >= seasonStart && e.EndDate < seasonEnd));

        var elements = await chosen
            .Select(e => new
            {
                Element = e,
                e.Course.SueCode,
                e.Course.Prefix,
                e.Course.Semester,
                e.CourseId,
                City = e.Campus.Name,
                e.Campus.IsVirtual,
                EventId = (int?)e.AssessmentEvent!.Id,
                HasNote = e.AssessmentEvent != null && e.AssessmentEvent.Note != ""
            })
            .ToListAsync(ct);
        elements = elements
            .OrderBy(e => e.Semester)
            .ThenBy(e => e.Prefix, StringComparer.Ordinal)
            .ThenBy(e => e.Element.Nickname, StringComparer.Ordinal)
            .ThenBy(e => e.Element.Id)
            .ToList();

        // Counted in the database: the students themselves are never loaded.
        var holds = (await db.Enrollment.AsNoTracking()
                .Where(x => chosen.Any(e => e.Id == x.PlanningElementId))
                .GroupBy(x => new { x.PlanningElementId, x.Hold })
                .Select(g => new { g.Key.PlanningElementId, g.Key.Hold, Students = g.Count() })
                .ToListAsync(ct))
            .ToLookup(x => x.PlanningElementId);

        var handIns = (await db.AssessmentHandIn.AsNoTracking()
                .Where(h => chosen.Any(e => e.Id == h.AssessmentEvent.PlanningElementId))
                .OrderBy(h => h.HandInDate)
                .Select(h => new { h.AssessmentEventId, h.HandInDate })
                .ToListAsync(ct))
            .ToLookup(h => h.AssessmentEventId, h => h.HandInDate);

        var coTaught = (await db.PlanningEventFacts.AsNoTracking()
                .Select(f => new { f.AssessmentEventId, f.CoTaught })
                .ToListAsync(ct))
            .ToDictionary(f => f.AssessmentEventId, f => f.CoTaught);

        var courseTeachers = (await db.CourseTeacher.AsNoTracking()
                .Select(t => new { t.CourseId, t.TeacherId })
                .ToListAsync(ct))
            .ToLookup(t => t.CourseId, t => t.TeacherId);

        var unavailable = (await db.TeacherConstraint.AsNoTracking()
                .Select(c => new { c.TeacherId, c.ConstraintDate, c.ConstraintType })
                .ToListAsync(ct))
            .Where(c => shownDays.Contains(c.ConstraintDate))
            .ToLookup(c => c.TeacherId);

        var sessionsOf = sessions.ToLookup(s => s.ElementId);
        var initials = (await db.Teacher.AsNoTracking()
                .Select(t => new { t.Id, t.User.Name, t.User.Email })
                .ToListAsync(ct))
            .ToDictionary(t => t.Id, t => TeacherInitials.Of(t.Name, t.Email));
        var teacherCodes = new Dictionary<int, string>();
        var unnamed = 0;

        return elements.Select(e =>
        {
            var element = e.Element;
            var own = sessionsOf[element.Id].ToList();

            // The teachers of the planned exams, otherwise the teachers of the course.
            var teachers = own.SelectMany(s => s.TeacherIds).Distinct().Order().ToList();
            if (teachers.Count == 0) teachers = courseTeachers[e.CourseId].Distinct().Order().ToList();
            foreach (var id in teachers.Where(id => !teacherCodes.ContainsKey(id)))
                teacherCodes[id] = initials[id] ?? $"U{++unnamed:00}";

            var classes = holds[element.Id].OrderBy(h => h.Hold, StringComparer.Ordinal).ToList();

            return new ScheduleExportRow(
                e.Prefix,
                e.Semester > 0 ? e.Semester : null,
                e.SueCode,
                element.Name,
                element.Nickname,
                Lines(classes.Select(h => h.Hold)),
                element.ECTS,
                // Until the Opslagsark is imported, the number that came with the planning element.
                Lines(classes.Select(h => h.Students.ToString())) ?? element.ExecutionElementCount.ToString(),
                element.StartDate,
                element.EndDate,
                element.ActivityOffering,
                element.GradingScale,
                element.AssessmentType == PlanningEducationElement.Assessment.External ? "Ekstern" : "Intern",
                ExamForm(element),
                e.EventId is int eventId && coTaught.GetValueOrDefault(eventId) == false ? "-" : null,
                Duration(element, own),
                e.HasNote ? "Se note i ExamPlanner" : "-",
                own.Count == 0 ? "Ikke planlagt" : string.Join("\n", own.Select(Describe)),
                teachers.Count == 0 ? null : string.Join("+", teachers.Select(id => teacherCodes[id])),
                VirtualExams.IsVirtual(e.IsVirtual, element.ActivityOffering) ? $"{e.City} (e-læring)" : e.City,
                e.EventId is int id2 ? Lines(handIns[id2].Select(d => d.ToString("dd-MM-yyyy"))) : null,
                Days(own, teachers.SelectMany(id => unavailable[id].Select(c =>
                    (c.ConstraintDate, Text: c.ConstraintType == ConstraintType.MustToHave ? $"-{teacherCodes[id]}" : $"(-{teacherCodes[id]})")))));
        }).ToList();
    }

    private static string? Lines(IEnumerable<string> values) =>
        string.Join("\n", values) is { Length: > 0 } text ? text : null;

    private static string? ExamForm(PlanningEducationElement e) =>
        e.CombinedWrittenOral || (e.Written && e.Oral) ? "Kombineret skriftlig og mundtlig"
        : e.Project ? "Projekt"
        : e.Written ? "Skriftlig"
        : e.Oral ? "Mundtlig"
        : e.PracticalExam ? "Praktisk prøve"
        : e.CompletionAssessment ? "Gennemførelse"
        : null;

    // A written exam lasts as long as its booking. An oral booking holds many students, so its length says
    // nothing about the time per student, and that is what this column is for.
    private static string? Duration(PlanningEducationElement e, List<Session> sessions)
    {
        if (ExamForm(e) != "Skriftlig") return null;

        var lengths = sessions
            .Where(s => s.Start is not null && s.End is not null)
            .Select(s => (int)(s.End!.Value - s.Start!.Value).TotalMinutes)
            .Distinct()
            .ToList();
        if (lengths.Count != 1) return null;

        var (hours, minutes) = (lengths[0] / 60, lengths[0] % 60);
        return minutes != 0 ? $"{lengths[0]} min." : hours == 1 ? "1 time" : $"{hours} timer";
    }

    // The sheet has no columns for time and room, so they are written as a remark: "12/1 kl. 09.00-13.00, C05.15".
    private static string Describe(Session s)
    {
        var time = s.Start is { } start && s.End is { } end ? $" kl. {start:HH\\.mm}-{end:HH\\.mm}" : "";
        var room = string.IsNullOrWhiteSpace(s.Room) ? "" : $", {s.Room}";
        return $"{s.Date.Day}/{s.Date.Month}{time}{room}";
    }

    // The calendar of one row: the class ("X") or an "x" on the days with an exam, and below it who cannot be there.
    private static Dictionary<DateOnly, string> Days(List<Session> sessions, IEnumerable<(DateOnly Date, string Text)> unavailable)
    {
        var days = sessions
            .GroupBy(s => s.Date)
            .ToDictionary(g => g.Key, g => string.Join("\n", g.Select(s => Mark(s.GroupLabel)).Distinct()));

        foreach (var day in unavailable.GroupBy(u => u.Date))
        {
            var text = string.Join(", ", day.Select(u => u.Text));
            days[day.Key] = days.TryGetValue(day.Key, out var mark) ? $"{mark}\n{text}" : text;
        }

        return days;
    }

    // The group of a booking is free text, so only what is clearly a class or group code is shown
    // ("X", "FI", "MA/SW", "Hold 2"). Anything else, which could be a name, becomes a plain "x".
    private static string Mark(string groupLabel) =>
        GroupCode.IsMatch(groupLabel.Trim()) ? groupLabel.Trim() : "x";

    private static readonly Regex GroupCode = new(
        @"^((?i:hold|gruppe|grp\.?|group|class)\s*)?([A-Za-z]|[A-Z]{2}|[A-Za-z]?\d{1,2})(\s*[,/+&-]\s*([A-Za-z]|[A-Z]{2}|[A-Za-z]?\d{1,2}))*$",
        RegexOptions.Compiled);

    // ---------- Anonymizing ----------

    private async Task<IdentityGuard> GuardAsync(CancellationToken ct)
    {
        // The imported students are called by their id, so their names are ids as well.
        // A teacher whose name is just the initials is meant to be in the file.
        var names = (await db.User.AsNoTracking()
                .Where(u => u.Student != null || u.Teacher != null)
                .Select(u => new { u.Name, u.Email, IsTeacher = u.Teacher != null })
                .ToListAsync(ct))
            .Where(u => !u.IsTeacher || !u.Name.Trim().Equals(TeacherInitials.Of(u.Name, u.Email), StringComparison.OrdinalIgnoreCase))
            .Select(u => u.Name);
        var numbers = await db.Student.AsNoTracking().Select(s => s.SourceStudentId).ToListAsync(ct);
        return new IdentityGuard(names, numbers);
    }
}
