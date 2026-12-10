using DatabaseConnection.DBContext;
using ExamPlannerServer.Contracts;
using ExamPlannerServer.Dto;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Service;

/// <summary>
/// Finds students and teachers who are booked more than once on the same day in one exam plan.
/// It only reads: the result is shown to the planner, who decides what to do.
///
/// Students: two DIFFERENT exams on one day. (Two bookings of the same exam are groups taking turns.)
/// Teachers: two different exams on one day, or two bookings of the same exam at the same time.
/// </summary>
public class OverlapService(AppDbContext db)
{
    private const int PreviewId = 0;

    private sealed record Booking(
        int SessionId,
        Guid ElementId,
        string Nickname,
        string Campus,
        DateOnly Date,
        TimeOnly? Start,
        TimeOnly? End,
        int[] AssignedStudentIds,
        int[] TeacherIds);

    public async Task<List<OverlapDto>> GetAsync(int scheduleId)
    {
        var bookings = await BookingsAsync(scheduleId);
        return await FindAsync(bookings);
    }

    // The overlaps the plan would have with this booking in it, limited to those that involve the booking.
    public async Task<List<OverlapDto>> PreviewAsync(int scheduleId, OverlapPreviewRequest request)
    {
        if (request.PlanningElementId is null || request.ExamDate is null)
            throw new ApiException(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "Choose an exam and a date.");

        var element = await db.PlanningEducationElement.AsNoTracking()
                          .Where(e => e.Id == request.PlanningElementId)
                          .Select(e => new { e.Nickname, Campus = e.Campus.Name })
                          .FirstOrDefaultAsync()
                      ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.PlanningElementNotFound,
                          $"Planning element {request.PlanningElementId} does not exist.");

        var bookings = await BookingsAsync(scheduleId);
        var edited = bookings.FirstOrDefault(b => b.SessionId == request.SessionId);
        if (edited is not null) bookings.Remove(edited);

        bookings.Add(new Booking(
            PreviewId,
            request.PlanningElementId.Value,
            element.Nickname,
            element.Campus,
            request.ExamDate.Value,
            request.StartTime,
            request.EndTime,
            edited?.ElementId == request.PlanningElementId ? edited!.AssignedStudentIds : [],
            (request.TeacherIds ?? []).Distinct().ToArray()));

        var overlaps = await FindAsync(bookings.Where(b => b.Date == request.ExamDate).ToList(), bookings);
        return overlaps.Where(o => o.Sessions.Any(s => s.SessionId == PreviewId)).ToList();
    }

    private async Task<List<Booking>> BookingsAsync(int scheduleId)
    {
        if (!await db.Schedule.AnyAsync(s => s.Id == scheduleId))
            throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.ScheduleNotFound, $"Exam plan {scheduleId} does not exist.");

        var rows = await db.ExamSession.AsNoTracking()
            .Where(x => x.ScheduleId == scheduleId)
            .Select(x => new
            {
                x.Id,
                ElementId = x.AssessmentEvent.PlanningElementId,
                x.AssessmentEvent.PlanningEducationElement.Nickname,
                Campus = x.Campus!.Name,
                x.Date,
                x.StartTime,
                x.EndTime,
                Students = x.StudentExamAssignments!.Select(a => a.StudentId).ToList(),
                Teachers = x.TeacherAssignments!.Select(a => a.TeacherId).ToList()
            })
            .ToListAsync();

        return rows
            .Select(r => new Booking(r.Id, r.ElementId, r.Nickname, r.Campus, r.Date, r.StartTime, r.EndTime,
                r.Students.ToArray(), r.Teachers.ToArray()))
            .ToList();
    }

    // allBookings is the whole plan; it is only needed to see whether an exam is split over several bookings.
    private async Task<List<OverlapDto>> FindAsync(List<Booking> bookings, List<Booking>? allBookings = null)
    {
        var elementIds = bookings.Select(b => b.ElementId).Distinct().ToList();
        var enrolled = (await db.Enrollment.AsNoTracking()
                .Where(e => elementIds.Contains(e.PlanningElementId))
                .Select(e => new { e.PlanningElementId, e.StudentId })
                .ToListAsync())
            .ToLookup(e => e.PlanningElementId, e => e.StudentId);

        // The students of a booking: those assigned to it, otherwise everybody enrolled in its exam.
        IEnumerable<int> StudentsOf(Booking b) =>
            b.AssignedStudentIds.Length > 0 ? b.AssignedStudentIds : enrolled[b.ElementId].Distinct();

        var split = (allBookings ?? bookings)
            .GroupBy(b => b.ElementId)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();

        var found = new List<(List<Booking> Bookings, List<int> Students, List<int> Teachers)>();
        foreach (var day in bookings.GroupBy(b => b.Date))
        {
            var students = Clashes(day, StudentsOf, (a, b) => a.ElementId != b.ElementId);
            var teachers = Clashes(day, b => b.TeacherIds, (a, b) => a.ElementId != b.ElementId || TimesOverlap(a, b));

            foreach (var key in students.Keys.Union(teachers.Keys))
            {
                var involved = (students.TryGetValue(key, out var s) ? s.Bookings : teachers[key].Bookings)
                    .OrderBy(b => b.Start).ThenBy(b => b.Nickname).ToList();
                found.Add((involved, s.People ?? [], teachers.TryGetValue(key, out var t) ? t.People : []));
            }
        }

        var studentNames = await NamesAsync(db.Student.AsNoTracking().Select(x => new OverlapPersonDto(x.Id, x.User.Name)),
            found.SelectMany(f => f.Students));
        var teacherNames = await NamesAsync(db.Teacher.AsNoTracking().Select(x => new OverlapPersonDto(x.Id, x.User.Name)),
            found.SelectMany(f => f.Teachers));

        return found
            .Select(f => new OverlapDto(
                f.Bookings[0].Date,
                AnyTimesOverlap(f.Bookings),
                f.Students.Count > 0 && f.Bookings.Any(b => b.AssignedStudentIds.Length == 0 && split.Contains(b.ElementId)),
                f.Bookings.Select(b => new OverlapSessionDto(b.SessionId, b.Nickname, b.Start, b.End, b.Campus)).ToList(),
                People(f.Students, studentNames),
                People(f.Teachers, teacherNames)))
            .OrderBy(o => o.Date)
            .ThenByDescending(o => o.TimesOverlap)
            .ThenBy(o => o.Sessions[0].Nickname)
            .ToList();
    }

    // For each person: the bookings of the day that clash for them. People with the same bookings are grouped,
    // so a whole class with two exams is one entry and not thirty.
    private static Dictionary<string, (List<Booking> Bookings, List<int> People)> Clashes(
        IEnumerable<Booking> day,
        Func<Booking, IEnumerable<int>> peopleOf,
        Func<Booking, Booking, bool> clash)
    {
        var groups = new Dictionary<string, (List<Booking> Bookings, List<int> People)>();
        var byPerson = day
            .SelectMany(b => peopleOf(b).Select(person => (person, booking: b)))
            .GroupBy(x => x.person, x => x.booking);

        foreach (var person in byPerson)
        {
            var mine = person.ToList();
            var clashing = mine
                .Where(a => mine.Any(b => b.SessionId != a.SessionId && clash(a, b)))
                .OrderBy(b => b.SessionId)
                .ToList();
            if (clashing.Count == 0) continue;

            var key = string.Join(",", clashing.Select(b => b.SessionId));
            if (!groups.ContainsKey(key)) groups[key] = (clashing, []);
            groups[key].People.Add(person.Key);
        }

        return groups;
    }

    private static bool AnyTimesOverlap(List<Booking> bookings) =>
        bookings.SelectMany((a, i) => bookings.Skip(i + 1).Select(b => TimesOverlap(a, b))).Any(overlap => overlap);

    // A booking without times is treated as taking the whole day. Back-to-back exams do not overlap.
    private static bool TimesOverlap(Booking a, Booking b) =>
        a.Start is null || a.End is null || b.Start is null || b.End is null
        || (a.Start < b.End && b.Start < a.End);

    private static async Task<Dictionary<int, string>> NamesAsync(IQueryable<OverlapPersonDto> people, IEnumerable<int> ids)
    {
        var wanted = ids.ToHashSet();
        if (wanted.Count == 0) return [];

        // Filtered in memory: EF cannot filter on a value that is already shaped into the DTO.
        return (await people.ToListAsync()).Where(p => wanted.Contains(p.Id)).ToDictionary(p => p.Id, p => p.Name);
    }

    private static List<OverlapPersonDto> People(List<int> ids, Dictionary<int, string> names) =>
        ids.Select(id => new OverlapPersonDto(id, names.GetValueOrDefault(id, $"#{id}")))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
