using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Service;

// The exam (AssessmentEvent) of a planning element. The import does not make it: it is made the first time
// something needs it, which is when the element is planned or when its priority details are filled in.
public static class ExamEvents
{
    // What kind of exam the planning element describes, from the flags of the import and the course code.
    // A project is a SEP, and so is a course whose code starts with SEP (semester projects: the import does
    // not always mark them as projects).
    // Anything with a written part (also combined with an oral one) is Written. What is left is Oral:
    // oral, practical and the elements without any exam form. This is what the priority order reads.
    public static ExamType TypeOf(bool written, bool combinedWrittenOral, bool project, string? courseCode) =>
        project || (courseCode ?? "").StartsWith("SEP", StringComparison.OrdinalIgnoreCase) ? ExamType.Sep : written || combinedWrittenOral ? ExamType.Written : ExamType.Oral;

    // The id of the exam of this element, made if it does not exist yet. Null when the element does not exist.
    public static async Task<int?> EnsureAsync(AppDbContext db, Guid planningElementId)
    {
        var element = await db.PlanningEducationElement.AsNoTracking()
            .Where(e => e.Id == planningElementId)
            .Select(e => new { ExamId = (int?)e.AssessmentEvent!.Id, e.Written, e.CombinedWrittenOral, e.Project, e.Course.SueCode })
            .FirstOrDefaultAsync();
        if (element is null) return null;
        if (element.ExamId is not null) return element.ExamId.Value;

        var exam = new AssessmentEvent
        {
            PlanningElementId = planningElementId,
            ExamType = TypeOf(element.Written, element.CombinedWrittenOral, element.Project, element.SueCode),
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
            // Someone else made the exam of the same element at the same moment.
            db.Entry(exam).State = EntityState.Detached;
            var existing = await db.AssessmentEvent
                .Where(a => a.PlanningElementId == planningElementId)
                .Select(a => (int?)a.Id)
                .FirstOrDefaultAsync();
            if (existing is null) throw;
            return existing.Value;
        }
    }
}
