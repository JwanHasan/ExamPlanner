namespace ExamPlannerServer.Dto;

// ---------- Overlap flags (information only, nothing is ever refused because of them) ----------

// One booking that takes part in an overlap. SessionId 0 is the exam that is being previewed, not saved yet.
public record OverlapSessionDto(int SessionId, string Nickname, TimeOnly? StartTime, TimeOnly? EndTime, string Campus);

public record OverlapPersonDto(int Id, string Name);

// The people who all have the same set of exams on one day.
// TimesOverlap: the exams also run at the same time. Uncertain: an exam is split over several bookings and no
// students are assigned to each, so a listed student might belong to another booking.
public record OverlapDto(
    DateOnly Date,
    bool TimesOverlap,
    bool Uncertain,
    List<OverlapSessionDto> Sessions,
    List<OverlapPersonDto> Students,
    List<OverlapPersonDto> Teachers);

// The booking a planner is about to save. SessionId is set when an existing booking is being changed.
public class OverlapPreviewRequest
{
    public int? SessionId { get; set; }
    public Guid? PlanningElementId { get; set; }
    public DateOnly? ExamDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public TimeOnly? EndTime { get; set; }
    public List<int>? TeacherIds { get; set; }
}

// ---------- Teachers ----------

public record TeacherDto(int Id, string Name, string Email);

public class CreateTeacherRequest
{
    public string? Name { get; set; }
    public string? Email { get; set; }
}
