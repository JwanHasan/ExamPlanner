namespace ExamPlannerServer.Dto;

// ---------- Responses ----------

public record ScheduleSummaryDto(int Id, string Name, bool Approved, int Version, DateOnly? FirstDay, DateOnly? LastDay);

public record ScheduleDto(
    int Id,
    string Name,
    bool Approved,
    int Version,
    DateOnly? FirstDay,
    DateOnly? LastDay,
    List<ExamSessionDto> Sessions,
    List<int> UnplacedExams);

public record ExamSessionDto(
    int Id,
    int ExamId,
    Guid PlanningElementId,
    DateOnly ExamDate,
    string SessionType,
    bool Locked,
    string Note,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    string GroupLabel,
    string RowVersion,
    string Nickname,
    int CourseId,
    string CourseCode,
    string CourseName,
    int? RoomId,
    string? RoomName,
    int CampusId,
    string Campus,
    List<SessionTeacherDto> Teachers);

public record SessionTeacherDto(int Id, string Name);

// ---------- Requests ----------

public class ExamDayRequest
{
    public DateOnly? Date { get; set; }
    public string? Type { get; set; }
    public bool? Usable { get; set; }
}

public class CreateScheduleRequest
{
    public string? Name { get; set; }
    public List<ExamDayRequest>? ExamDays { get; set; }
}

public class CreateSessionRequest
{
    public Guid? PlanningElementId { get; set; }
    public DateOnly? ExamDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public TimeOnly? EndTime { get; set; }
    public int? RoomId { get; set; }
    public string? GroupLabel { get; set; }
    public List<int>? TeacherIds { get; set; }
}

public class UpdateSessionRequest
{
    public Guid? PlanningElementId { get; set; }
    public DateOnly? ExamDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public TimeOnly? EndTime { get; set; }
    public int? RoomId { get; set; }

    // A left-out roomId means "unchanged", so taking the room away (online exams only) needs its own field.
    public bool? RemoveRoom { get; set; }

    public string? GroupLabel { get; set; }
    public string? RowVersion { get; set; }

    // The teachers of the exam. Left out: they stay as they are. An empty list removes them all.
    public List<int>? TeacherIds { get; set; }
}
