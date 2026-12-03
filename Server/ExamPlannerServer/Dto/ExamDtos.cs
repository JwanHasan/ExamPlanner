namespace ExamPlannerServer.Dto;

// API_CONTRACT.md 9.1, one per planning element. Id is null until the element is planned for the first time;
// the fields after Classes were added in 1.1.
public record ExamDto(
    int? Id,
    string GradingScale,
    string ExaminerType,
    string ExamFormat,
    string Prerequisites,
    string Duration,
    string PlanningResponsible,
    string City,
    string Remarks,
    int Priority,
    List<ExamClassDto> Classes,
    Guid PlanningElementId,
    string Nickname,
    string Name,
    int CourseId,
    string CourseCode,
    string CourseName,
    int CampusId,
    DateOnly StartDate,
    DateOnly EndDate);

public record ExamClassDto(int Id, string ClassCode);
