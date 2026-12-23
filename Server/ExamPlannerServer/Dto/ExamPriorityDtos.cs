namespace ExamPlannerServer.Dto;

// The four things about an exam that the PO's priority order needs and the import does not know.
// Null means "not confirmed yet".
public record PriorityFactsDto(bool? CoTaught, bool? SmallSemester, bool? GraduatingStudents, bool? LargeClass);

// One exam in the priority order. Tier 1 is planned first, tier 9 last.
public record ExamPriorityDto(
    Guid PlanningElementId,
    string Nickname,
    string CourseCode,
    string CourseName,
    string City,
    int Tier,
    string Reason,
    int StudentCount,
    int ClashCount,
    bool Planned,
    string[] Notes,
    PriorityFactsDto Facts);

public class PriorityFactsRequest
{
    public bool? CoTaught { get; set; }
    public bool? SmallSemester { get; set; }
    public bool? GraduatingStudents { get; set; }
    public bool? LargeClass { get; set; }
}
