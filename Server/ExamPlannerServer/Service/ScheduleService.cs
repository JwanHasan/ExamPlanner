using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Service;

public class ScheduleService(AppDbContext db) : IScheduleService
{
    // The database has no version number yet, so every plan is version 1.
    private const int PlanVersion = 1;

    // ---------- Schedules ----------

    public async Task<List<ScheduleSummaryDto>> GetAllAsync()
    {
        var plans = await db.Schedule.AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.Version,
                s.Approved,
                FirstDay = s.ExamDays.Min(d => (DateTime?)d.Date),
                LastDay = s.ExamDays.Max(d => (DateTime?)d.Date)
            })
            .ToListAsync();

        return plans
            .Select(s => new ScheduleSummaryDto(s.Id, s.Version, s.Approved, PlanVersion, ToDate(s.FirstDay), ToDate(s.LastDay)))
            .ToList();
    }

    public async Task<ScheduleDto?> GetCurrentAsync()
    {
        var latestId = await db.Schedule.AsNoTracking()
            .OrderByDescending(s => s.Id)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync();

        return latestId is null ? null : await GetAsync(latestId.Value);
    }

    public async Task<ScheduleDto?> GetAsync(int scheduleId)
    {
        var plan = await db.Schedule.AsNoTracking()
            .Where(s => s.Id == scheduleId)
            .Select(s => new
            {
                s.Id,
                s.Version,
                s.Approved,
                FirstDay = s.ExamDays.Min(d => (DateTime?)d.Date),
                LastDay = s.ExamDays.Max(d => (DateTime?)d.Date)
            })
            .FirstOrDefaultAsync();
        if (plan is null) return null;

        var sessions = await SessionsOf(db.ExamSession.Where(x => x.ScheduleId == scheduleId)).ToListAsync();
        return new ScheduleDto(plan.Id, plan.Version, plan.Approved, PlanVersion, ToDate(plan.FirstDay), ToDate(plan.LastDay), sessions, []);
    }

    public async Task<ScheduleDto> CreateAsync(CreateScheduleRequest request)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) throw BadRequest("Give the exam plan a name.");

        var days = new List<ExamDay>();
        foreach (var day in request.ExamDays ?? new List<ExamDayRequest>())
        {
            if (day.Date is null) throw BadRequest("Every exam day needs a date.");
            if (!Enum.TryParse<ExamDayType>(day.Type ?? nameof(ExamDayType.Ordinary), true, out var type) || !Enum.IsDefined(type))
                throw BadRequest($"Unknown exam day type \"{day.Type}\". Use Ordinary or ReExam.");

            days.Add(new ExamDay { Date = ToUtc(day.Date.Value), ExamDayType = type, Usable = day.Usable ?? true });
        }
        if (days.Select(d => d.Date).Distinct().Count() != days.Count) throw BadRequest("An exam day is listed twice.");

        var schedule = new Schedule { Version = name, Approved = false, ExamDays = days };
        db.Schedule.Add(schedule);
        await db.SaveChangesAsync();

        return (await GetAsync(schedule.Id))!;
    }

    // ---------- Exam sessions ----------

    public async Task<ExamSessionDto> AddSessionAsync(int scheduleId, CreateSessionRequest request)
    {
        if (request.PlanningElementId is null || request.ExamDate is null || request.StartTime is null || request.EndTime is null)
            throw BadRequest("Choose an exam, a date and a start and end time.");

        CheckTimes(request.StartTime.Value, request.EndTime.Value);
        await CheckEditableAsync(scheduleId);
        await CheckExamDayAsync(scheduleId, request.ExamDate.Value);
        // A session takes place at the campus of its room. Only an online exam can do without one.
        var campusId = request.RoomId is int newRoomId
            ? await CampusOfRoomAsync(newRoomId)
            : await CampusOfOnlineExamAsync(request.PlanningElementId.Value);
        var teacherIds = await CheckTeachersAsync(request.TeacherIds);
        var examId = await ExamOfElementAsync(request.PlanningElementId.Value);

        // ExamSession fills AssessmentEvent and Schedule with empty objects by default, and Entity Framework
        // would try to insert those as well. Clearing them makes it use only the ids.
        var session = new ExamSession
        {
            AsseessmenEventId = examId,
            ScheduleId = scheduleId,
            RoomId = request.RoomId,
            CampusId = campusId,
            Date = request.ExamDate.Value,
            StartTime = request.StartTime.Value,
            EndTime = request.EndTime.Value,
            GroupLabel = request.GroupLabel?.Trim() ?? "",
            LockDate = false,
            RowVersion = NewRowVersion(),
            AssessmentEvent = null!,
            Schedule = null!,
            TeacherAssignments = teacherIds?
                .Select(id => new TeacherAssignment { TeacherId = id, Role = TeacherRole.Internal })
                .ToList()
        };
        db.ExamSession.Add(session);
        await db.SaveChangesAsync();

        return await SessionsOf(db.ExamSession.Where(x => x.Id == session.Id)).FirstAsync();
    }

    public async Task<ExamSessionDto> UpdateSessionAsync(int scheduleId, int sessionId, UpdateSessionRequest request)
    {
        if (request.PlanningElementId is null && request.ExamDate is null && request.StartTime is null && request.EndTime is null
            && request.RoomId is null && request.RemoveRoom != true && request.GroupLabel is null && request.TeacherIds is null)
            throw BadRequest("Nothing to change: send a planningElementId, examDate, startTime, endTime, roomId, removeRoom, groupLabel or teacherIds.");

        var removeRoom = request.RemoveRoom == true;
        if (removeRoom && request.RoomId is not null) throw BadRequest("Send a roomId or removeRoom, not both.");

        await CheckEditableAsync(scheduleId);
        var current = await db.ExamSession.AsNoTracking()
                          .Where(x => x.Id == sessionId && x.ScheduleId == scheduleId)
                          .Select(x => new { x.AsseessmenEventId, x.Date, x.StartTime, x.EndTime, x.RoomId, x.CampusId, x.GroupLabel, x.RowVersion, x.AssessmentEvent.PlanningElementId })
                          .FirstOrDefaultAsync()
                      ?? throw SessionNotFound(scheduleId, sessionId);
        if (request.RowVersion is not null && request.RowVersion != current.RowVersion) throw SessionChanged();

        var date = request.ExamDate ?? current.Date;
        var start = request.StartTime ?? current.StartTime;
        var end = request.EndTime ?? current.EndTime;
        var roomId = removeRoom ? null : request.RoomId ?? current.RoomId;
        var elementId = request.PlanningElementId ?? current.PlanningElementId;
        var groupLabel = request.GroupLabel?.Trim() ?? current.GroupLabel;

        if (start is TimeOnly startTime &&
            end is TimeOnly endTime)
        {
            CheckTimes(startTime, endTime);
        }
        if (request.ExamDate is not null) await CheckExamDayAsync(scheduleId, date);
        var campusId = request.RoomId is int requestedRoomId ? await CampusOfRoomAsync(requestedRoomId) : current.CampusId;
        // Taking the room away, or changing which exam a session without a room is for,
        // is only allowed when the exam is online.
        if (roomId is null && (removeRoom || elementId != current.PlanningElementId))
            campusId = await CampusOfOnlineExamAsync(elementId);
        var teacherIds = await CheckTeachersAsync(request.TeacherIds);
        var examId = request.PlanningElementId is null ? current.AsseessmenEventId : await ExamOfElementAsync(request.PlanningElementId.Value);
        var rowVersion = NewRowVersion();

        // The exam and its teachers are saved together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Updated in the database directly, so no ExamSession object (with its empty defaults) is tracked.
        // The row version in the filter makes sure nobody else changed the session in the meantime.
        var updated = await db.ExamSession
            .Where(x => x.Id == sessionId && x.RowVersion == current.RowVersion)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.AsseessmenEventId, examId)
                .SetProperty(x => x.Date, date)
                .SetProperty(x => x.StartTime, start)
                .SetProperty(x => x.EndTime, end)
                .SetProperty(x => x.RoomId, roomId)
                .SetProperty(x => x.CampusId, campusId)
                .SetProperty(x => x.GroupLabel, groupLabel)
                .SetProperty(x => x.RowVersion, rowVersion));
        if (updated == 0) throw SessionChanged();

        if (teacherIds is not null) await SetTeachersAsync(sessionId, teacherIds);
        await transaction.CommitAsync();

        return await SessionsOf(db.ExamSession.Where(x => x.Id == sessionId)).FirstAsync();
    }

    public async Task DeleteSessionAsync(int scheduleId, int sessionId)
    {
        await CheckEditableAsync(scheduleId);
        var deleted = await db.ExamSession
            .Where(x => x.Id == sessionId && x.ScheduleId == scheduleId)
            .ExecuteDeleteAsync();

        if (deleted == 0) throw SessionNotFound(scheduleId, sessionId);
    }

    // ---------- Rules ----------

    private async Task CheckEditableAsync(int scheduleId)
    {
        var approved = await db.Schedule
            .Where(s => s.Id == scheduleId)
            .Select(s => (bool?)s.Approved)
            .FirstOrDefaultAsync();

        if (approved is null)
            throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.ScheduleNotFound, $"Exam plan {scheduleId} does not exist.");
        if (approved.Value)
            throw new ApiException(StatusCodes.Status409Conflict, ErrorCodes.ScheduleApproved, "This exam plan is approved and can no longer be changed.");
    }

    private async Task CheckExamDayAsync(int scheduleId, DateOnly date)
    {
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.NotAnExamDay, "Exams can only be planned on weekdays.");

        var days = await db.ExamDay
            .Where(d => d.ScheduleId == scheduleId)
            .Select(d => new { d.Date, d.Usable })
            .ToListAsync();

        if (days.Count > 0 && !days.Any(d => d.Usable && DateOnly.FromDateTime(d.Date) == date))
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.NotAnExamDay, $"{date:dd-MM-yyyy} is not an exam day in this plan.");
    }

    private static void CheckTimes(TimeOnly start, TimeOnly end)
    {
        if (start >= end) throw BadRequest("The exam has to end after it starts.");
    }

    // A session belongs to the exam (AssessmentEvent) of a planning element. The import does not make exams,
    // so an element gets its exam the first time it is planned.
    private async Task<int> ExamOfElementAsync(Guid planningElementId)
    {
        var element = await db.PlanningEducationElement.AsNoTracking()
                          .Where(e => e.Id == planningElementId)
                          .Select(e => new { ExamId = (int?)e.AssessmentEvent!.Id, e.Oral, e.Project })
                          .FirstOrDefaultAsync()
                      ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.PlanningElementNotFound,
                          $"Planning element {planningElementId} does not exist. Import the planning-element export first.");
        if (element.ExamId is not null) return element.ExamId.Value;

        var exam = new AssessmentEvent
        {
            PlanningElementId = planningElementId,
            ExamType = element.Project ? ExamType.Sep : element.Oral ? ExamType.Oral : ExamType.Written,
            Note = "",
            RequiredExamDays = 1
        };
        db.AssessmentEvent.Add(exam);
        try
        {
            await db.SaveChangesAsync();
            return exam.Id;
        }
        catch (DbUpdateException)
        {
            // Someone else planned the same element at the same moment and made its exam first.
            db.Entry(exam).State = EntityState.Detached;
            var existing = await db.AssessmentEvent
                .Where(a => a.PlanningElementId == planningElementId)
                .Select(a => (int?)a.Id)
                .FirstOrDefaultAsync();
            if (existing is null) throw;
            return existing.Value;
        }
    }

    // Null means "not sent". Every id has to be a teacher that exists.
    private async Task<List<int>?> CheckTeachersAsync(List<int>? teacherIds)
    {
        if (teacherIds is null) return null;

        var ids = teacherIds.Distinct().ToList();
        if (await db.Teacher.CountAsync(t => ids.Contains(t.Id)) != ids.Count)
            throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.TeacherNotFound, "One of the teachers does not exist.");

        return ids;
    }

    // Teachers that stay keep their role (internal or external).
    private async Task SetTeachersAsync(int sessionId, List<int> teacherIds)
    {
        await db.TeacherAssignment
            .Where(a => a.ExamSessionId == sessionId && !teacherIds.Contains(a.TeacherId))
            .ExecuteDeleteAsync();

        var kept = await db.TeacherAssignment
            .Where(a => a.ExamSessionId == sessionId)
            .Select(a => a.TeacherId)
            .ToListAsync();
        db.TeacherAssignment.AddRange(teacherIds.Except(kept)
            .Select(id => new TeacherAssignment { ExamSessionId = sessionId, TeacherId = id, Role = TeacherRole.Internal }));
        await db.SaveChangesAsync();
    }

    // The session takes place at the campus of its room.
    private async Task<int> CampusOfRoomAsync(int roomId) =>
        await db.Room
            .Where(r => r.Id == roomId)
            .Select(r => (int?)r.CampusId)
            .FirstOrDefaultAsync()
        ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.RoomNotFound, $"Room {roomId} does not exist.");

    private async Task<int> CampusOfOnlineExamAsync(Guid planningElementId)
    {
        var element = await db.PlanningEducationElement.AsNoTracking()
                          .Where(e => e.Id == planningElementId)
                          .Select(e => new { e.CampusId, e.Campus.IsVirtual, e.ActivityOffering })
                          .FirstOrDefaultAsync()
                      ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.PlanningElementNotFound,
                          $"Planning element {planningElementId} does not exist. Import the planning-element export first.");

        if (!VirtualExams.IsVirtual(element.IsVirtual, element.ActivityOffering))
            throw BadRequest("Choose a room. Only an online exam can be planned without one.");

        return element.CampusId;
    }

    // ---------- Helpers ----------

    private static IQueryable<ExamSessionDto> SessionsOf(IQueryable<ExamSession> sessions) =>
        sessions.AsNoTracking()
            .OrderBy(x => x.Date)
            .ThenBy(x => x.StartTime)
            .ThenBy(x => x.AssessmentEvent.PlanningEducationElement.Nickname)
            .Select(x => new ExamSessionDto(
                x.Id,
                x.AsseessmenEventId,
                x.AssessmentEvent.PlanningElementId,
                x.Date,
                "Ordinary",
                x.LockDate,
                x.AssessmentEvent.Note,
                x.StartTime,
                x.EndTime,
                x.GroupLabel,
                x.RowVersion,
                x.AssessmentEvent.PlanningEducationElement.Nickname,
                x.AssessmentEvent.PlanningEducationElement.CourseId,
                x.AssessmentEvent.PlanningEducationElement.Course.SueCode,
                x.AssessmentEvent.PlanningEducationElement.Course.Name,
                x.RoomId,
                x.Room!.Name,
                x.CampusId,
                x.Campus!.Name,
                x.TeacherAssignments!
                    .OrderBy(a => a.Teacher.User.Name)
                    .Select(a => new SessionTeacherDto(a.TeacherId, a.Teacher.User.Name))
                    .ToList()));

    private static string NewRowVersion() => Guid.NewGuid().ToString("N");

    private static DateOnly? ToDate(DateTime? value) => value is null ? null : DateOnly.FromDateTime(value.Value);

    // ExamDay.Date is a "timestamp with time zone" column, which only accepts UTC times.
    private static DateTime ToUtc(DateOnly date) => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private static ApiException BadRequest(string message) =>
        new(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, message);

    private static ApiException SessionNotFound(int scheduleId, int sessionId) =>
        new(StatusCodes.Status404NotFound, ErrorCodes.SessionNotFound, $"Exam session {sessionId} is not in exam plan {scheduleId}.");

    private static ApiException SessionChanged() =>
        new(StatusCodes.Status409Conflict, ErrorCodes.SessionChanged, "Someone else changed this exam in the meantime. Reload the plan and try again.");
}
