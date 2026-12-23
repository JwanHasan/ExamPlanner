using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using ExamPlannerServer.Dto;
using ExamPlannerServer.Planning;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Service;

// The PO's priority order for every exam that can be planned. It only informs: nothing in the planning
// depends on it, and an exam can be planned at any time, whatever its place in the order.
//
// The ranking itself is PriorityService (the nine tiers of the PO's description). It works on AssessmentEvents,
// and most planning elements do not have one yet, so this builds the same input from the planning elements.
public sealed class ExamPriorityService(AppDbContext db)
{
    private static readonly PriorityService Ranking = new();

    public async Task<List<ExamPriorityDto>> GetAsync(CancellationToken ct)
    {
        var elements = await db.PlanningEducationElement.AsNoTracking()
            .OrderBy(e => e.Nickname)
            .ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.Nickname,
                e.CampusId,
                City = e.Campus.Name,
                e.CourseId,
                CourseCode = e.Course.SueCode,
                CourseName = e.Course.Name,
                e.Course.Prefix,
                e.Written,
                e.CombinedWrittenOral,
                e.Project,
                EventId = (int?)e.AssessmentEvent!.Id
            })
            .ToListAsync(ct);

        var students = (await db.Enrollment.AsNoTracking()
                .Select(x => new { x.PlanningElementId, x.StudentId })
                .Distinct()
                .ToListAsync(ct))
            .ToLookup(x => x.PlanningElementId, x => x.StudentId);

        var teachers = (await db.CourseTeacher.AsNoTracking()
                .Select(x => new { x.CourseId, x.TeacherId })
                .ToListAsync(ct))
            .ToLookup(x => x.CourseId, x => x.TeacherId);

        var facts = await db.PlanningEventFacts.AsNoTracking()
            .ToDictionaryAsync(f => f.AssessmentEventId, ct);

        var plannedEvents = (await db.ExamSession.AsNoTracking()
                .Select(s => s.AsseessmenEventId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        // The type always comes from the flags of the element, so it is the same before and after the exam is planned.
        // PriorityService identifies exams by a number, so each element gets one for this ranking only.
        var events = elements.Select((e, index) =>
        {
            PlanningEventFacts? f = null;
            if (e.EventId is int eventId) facts.TryGetValue(eventId, out f);

            return new EventData(
                index + 1,
                e.Id,
                e.Nickname,
                e.CourseCode,
                e.CourseName,
                e.Prefix,
                ExamEvents.TypeOf(e.Written, e.CombinedWrittenOral, e.Project, e.CourseCode),
                1,
                e.CampusId,
                students[e.Id].Distinct().Order().ToArray(),
                [],
                teachers[e.CourseId].Distinct().Order().ToArray(),
                f?.CoTaught,
                f?.SmallSemester,
                f?.GraduatingStudents,
                f?.LargeClass,
                [],
                []);
        }).ToArray();

        var ranked = Ranking.Rank(new PlanningSnapshot(events, [], [], new Dictionary<DateOnly, bool>(), [], [], [], []));
        var byId = events.ToDictionary(e => e.PlanningElementId);
        var infoById = elements.ToDictionary(e => e.Id);

        return ranked.Select(item =>
        {
            var e = byId[item.PlanningElementId];
            var info = infoById[item.PlanningElementId];

            return new ExamPriorityDto(
                item.PlanningElementId,
                item.Nickname,
                item.CourseCode,
                item.CourseName,
                info.City,
                item.PriorityTier,
                item.Reason,
                item.StudentCount,
                item.ClashCount,
                info.EventId is int eventId && plannedEvents.Contains(eventId),
                item.DataWarnings,
                new PriorityFactsDto(e.CoTaught, e.SmallSemester, e.GraduatingStudents, e.LargeClass));
        }).ToList();
    }

    // Saves the four details of one exam. Anything left out is saved as "not confirmed".
    // The holds and the days to avoid that the planning API keeps for the same exam are not touched.
    // Returns false when the planning element does not exist.
    public async Task<bool> SetFactsAsync(Guid planningElementId, PriorityFactsRequest request, CancellationToken ct)
    {
        var eventId = await ExamEvents.EnsureAsync(db, planningElementId);
        if (eventId is null) return false;

        var facts = await db.PlanningEventFacts.FindAsync([eventId.Value], ct);
        if (facts is null)
        {
            facts = new PlanningEventFacts { AssessmentEventId = eventId.Value };
            db.PlanningEventFacts.Add(facts);
        }

        facts.CoTaught = request.CoTaught;
        facts.SmallSemester = request.SmallSemester;
        facts.GraduatingStudents = request.GraduatingStudents;
        facts.LargeClass = request.LargeClass;

        await db.SaveChangesAsync(ct);
        return true;
    }
}
