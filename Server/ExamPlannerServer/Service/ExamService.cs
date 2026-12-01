using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using ExamPlannerServer.Dto;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Service;

// The exams that can be planned: one per imported planning element. The import does not make the exam
// (AssessmentEvent) itself; the schedule makes it the first time the element is planned, so Id is null until then.
public class ExamService(AppDbContext db) : IExamService
{
    public async Task<List<ExamDto>> GetAllAsync(int? classId, int? priority, string? city)
    {
        var elements = db.PlanningEducationElement.AsNoTracking();

        if (classId is not null)
        {
            var classCode = await db.Class.Where(c => c.Id == classId).Select(c => c.ClassCode).FirstOrDefaultAsync();
            elements = elements.Where(e => e.Nickname == classCode);
        }
        if (priority is not null)
            elements = elements.Where(e => e.Course.PriorityTier == priority);
        if (!string.IsNullOrWhiteSpace(city))
        {
            var cityName = city.Trim().ToLower();
            elements = elements.Where(e => e.Campus.Name.ToLower() == cityName);
        }

        return await ToDtosAsync(elements);
    }

    public async Task<ExamDto?> GetAsync(int examId) =>
        (await ToDtosAsync(db.PlanningEducationElement.AsNoTracking().Where(e => e.AssessmentEvent!.Id == examId))).FirstOrDefault();

    private async Task<List<ExamDto>> ToDtosAsync(IQueryable<PlanningEducationElement> elements)
    {
        var rows = await elements
            .OrderBy(e => e.Nickname)
            .ThenBy(e => e.Name)
            .Select(e => new
            {
                ExamId = (int?)e.AssessmentEvent!.Id,
                Note = e.AssessmentEvent!.Note,
                e.Id,
                e.Nickname,
                e.Name,
                e.GradingScale,
                e.AssessmentType,
                e.CombinedWrittenOral,
                e.Oral,
                e.Written,
                e.Project,
                e.PracticalExam,
                e.StartDate,
                e.EndDate,
                e.CourseId,
                CourseCode = e.Course.SueCode,
                CourseName = e.Course.Name,
                Priority = e.Course.PriorityTier,
                e.CampusId,
                City = e.Campus.Name
            })
            .ToListAsync();

        var nicknames = rows.Select(r => r.Nickname).Distinct().ToList();
        var classes = (await db.Class.AsNoTracking()
                .Where(c => nicknames.Contains(c.ClassCode))
                .Select(c => new ExamClassDto(c.Id, c.ClassCode))
                .ToListAsync())
            .ToLookup(c => c.ClassCode);

        return rows.Select(r => new ExamDto(
                r.ExamId,
                r.GradingScale,
                r.AssessmentType == PlanningEducationElement.Assessment.Internal ? "Internal" : "External",
                ExamFormat(r.CombinedWrittenOral, r.Oral, r.Written, r.Project, r.PracticalExam),
                "",
                "",
                "",
                r.City,
                r.Note ?? "",
                r.Priority,
                classes[r.Nickname].ToList(),
                r.Id,
                r.Nickname,
                r.Name,
                r.CourseId,
                r.CourseCode,
                r.CourseName,
                r.CampusId,
                r.StartDate,
                r.EndDate))
            .ToList();
    }

    private static string ExamFormat(bool combined, bool oral, bool written, bool project, bool practical)
    {
        var parts = new List<string>();
        if (combined) parts.Add("Written and oral");
        if (oral) parts.Add("Oral");
        if (written) parts.Add("Written");
        if (project) parts.Add("Project");
        if (practical) parts.Add("Practical");
        return string.Join(", ", parts);
    }
}
