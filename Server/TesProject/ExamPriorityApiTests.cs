using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;

namespace TesProject;

// The PO's priority order of the exams, over HTTP. Every test makes its own campus and exams, and looks
// only at those, because the other tests share the same database.
public sealed class ExamPriorityApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed record World(HttpClient Client, int CampusId, string Tag);

    private async Task<World> WorldAsync()
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = ApiFactory.PlannerEmail, password = ApiFactory.Password });
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());

        var tag = Guid.NewGuid().ToString("N")[..8];
        var campusId = await factory.QueryDatabaseAsync(async db =>
        {
            var campus = new Campus { Name = "C-" + tag };
            db.Campuses.Add(campus);
            await db.SaveChangesAsync();
            return campus.Id;
        });
        return new World(client, campusId, tag);
    }

    // A planning element of a course with the given programme prefix and course code.
    private Task<Guid> ExamAsync(World world, string prefix, string code, bool oral = true, bool project = false, Action<PlanningEducationElement>? shape = null, params int[] students) =>
        factory.QueryDatabaseAsync(async db =>
        {
            var element = new PlanningEducationElement
            {
                Id = Guid.NewGuid(), Name = code, Nickname = $"{prefix}-{code}-{world.Tag}", ECTS = 5,
                Oral = oral, Written = !oral && !project, Project = project,
                Course = new Course { SueCode = code, Prefix = prefix, Name = code, ECTS = 5 },
                CampusId = world.CampusId
            };
            shape?.Invoke(element);
            db.PlanningEducationElement.Add(element);
            foreach (var student in students)
                db.Enrollment.Add(new Enrollment { StudentId = student, PlanningElementId = element.Id, Hold = "H" });
            await db.SaveChangesAsync();
            return element.Id;
        });

    private Task<int> StudentAsync() =>
        factory.QueryDatabaseAsync(async db =>
        {
            var id = (await db.Student.MaxAsync(s => (int?)s.Id) ?? 0) + 1;
            db.Student.Add(new Student
            {
                Id = id, SourceStudentId = id,
                User = new User { Name = "S", Email = $"{Guid.NewGuid():N}@students.invalid", Role = Role.Student }
            });
            await db.SaveChangesAsync();
            return id;
        });

    private static async Task<List<JsonElement>> RankingAsync(World world)
    {
        var all = await world.Client.GetFromJsonAsync<List<JsonElement>>("/api/v1/exams/priority");
        return all!.Where(e => e.GetProperty("nickname").GetString()!.EndsWith("-" + world.Tag)).ToList();
    }

    private static JsonElement Of(List<JsonElement> ranking, Guid id) =>
        ranking.Single(e => e.GetProperty("planningElementId").GetGuid() == id);

    private static Task<HttpResponseMessage> SetFactsAsync(World world, Guid id, bool? coTaught = null,
        bool? small = null, bool? graduating = null, bool? large = null) =>
        world.Client.PutAsJsonAsync($"/api/v1/exams/{id}/priority-facts", new
        {
            coTaught, smallSemester = small, graduatingStudents = graduating, largeClass = large
        });

    // ---------- the order ----------

    [Fact]
    public async Task TheExamsComeInTheOrderOfThePoRules()
    {
        var world = await WorldAsync();
        var rest = await ExamAsync(world, "MA", "ORAL1");
        var written = await ExamAsync(world, "MA", "WRIT1", oral: false);
        var gbtBpr1 = await ExamAsync(world, "XA", "BPR1");
        var itBpr2 = await ExamAsync(world, "IT", "BPR2");
        var gbtSep = await ExamAsync(world, "XH", "SEP4", oral: false, project: true);
        var shared = await ExamAsync(world, "MA", "SHAR1");
        var small = await ExamAsync(world, "SW", "SMAL1");
        var graduating = await ExamAsync(world, "BY", "GRAD1");
        var large = await ExamAsync(world, "BY", "LARG1");
        Assert.Equal(HttpStatusCode.NoContent, (await SetFactsAsync(world, shared, coTaught: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SetFactsAsync(world, small, small: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SetFactsAsync(world, graduating, graduating: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SetFactsAsync(world, large, large: true)).StatusCode);

        var ranking = await RankingAsync(world);

        Assert.Equal(
            new[] { written, gbtBpr1, itBpr2, gbtSep, shared, small, graduating, large, rest },
            ranking.Select(e => e.GetProperty("planningElementId").GetGuid()));
        Assert.Equal(
            Enumerable.Range(1, 9),
            ranking.Select(e => e.GetProperty("tier").GetInt32()));
        Assert.Equal("Written exam", Of(ranking, written).GetProperty("reason").GetString());
        Assert.Equal("GBT BPR1", Of(ranking, gbtBpr1).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task OnlyExamsWithAWrittenPart_AreWrittenExams()
    {
        var world = await WorldAsync();
        var combined = await ExamAsync(world, "MA", "COMB", shape: e => { e.Oral = false; e.CombinedWrittenOral = true; });
        var writtenAndOral = await ExamAsync(world, "MA", "BOTH", shape: e => e.Written = true);
        var practical = await ExamAsync(world, "MA", "PRAC", shape: e => { e.Oral = false; e.PracticalExam = true; });
        var noForm = await ExamAsync(world, "MA", "NONE", shape: e => e.Oral = false);

        var ranking = await RankingAsync(world);

        Assert.Equal(1, Of(ranking, combined).GetProperty("tier").GetInt32());
        Assert.Equal(1, Of(ranking, writtenAndOral).GetProperty("tier").GetInt32());
        Assert.Equal(9, Of(ranking, practical).GetProperty("tier").GetInt32());
        Assert.Equal(9, Of(ranking, noForm).GetProperty("tier").GetInt32());
    }

    [Fact]
    public async Task ASemesterProjectWithoutTheProjectFlag_IsStillASep()
    {
        var world = await WorldAsync();
        var sep = await ExamAsync(world, "XA", "SEP4", shape: e => e.Oral = false);

        Assert.Equal(4, Of(await RankingAsync(world), sep).GetProperty("tier").GetInt32());
    }

    [Fact]
    public async Task WithoutTheDetails_TheRestStaysInTheRest_AndTheExamSaysWhatIsNotConfirmed()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "IT", "PLAIN");

        var item = Of(await RankingAsync(world), exam);

        Assert.Equal(9, item.GetProperty("tier").GetInt32());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("facts").GetProperty("coTaught").ValueKind);
        var notes = item.GetProperty("notes").EnumerateArray().Select(n => n.GetString()).ToList();
        Assert.Contains("Co-teaching not confirmed.", notes);
        Assert.Contains("Small-semester status not confirmed.", notes);
    }

    [Fact]
    public async Task ExamsThatShareStudentsAreCounted()
    {
        var world = await WorldAsync();
        var shared = await StudentAsync();
        var onlyFirst = await StudentAsync();
        var first = await ExamAsync(world, "MA", "ONE", students: [shared, onlyFirst]);
        var second = await ExamAsync(world, "MA", "TWO", students: [shared]);
        var alone = await ExamAsync(world, "MA", "THREE");

        var ranking = await RankingAsync(world);

        Assert.Equal(2, Of(ranking, first).GetProperty("studentCount").GetInt32());
        Assert.Equal(1, Of(ranking, first).GetProperty("clashCount").GetInt32());
        Assert.Equal(1, Of(ranking, second).GetProperty("clashCount").GetInt32());
        Assert.Equal(0, Of(ranking, alone).GetProperty("clashCount").GetInt32());
    }

    // ---------- the four details ----------

    [Fact]
    public async Task SavingTheDetails_ChangesTheTier_AndTheyCanBeTakenBackToNotConfirmed()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "MA", "FACTS");

        var saved = await SetFactsAsync(world, exam, graduating: true, large: false);
        var after = Of(await RankingAsync(world), exam);

        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        Assert.Equal(7, after.GetProperty("tier").GetInt32());
        Assert.Equal("Graduating students", after.GetProperty("reason").GetString());
        Assert.True(after.GetProperty("facts").GetProperty("graduatingStudents").GetBoolean());
        Assert.False(after.GetProperty("facts").GetProperty("largeClass").GetBoolean());

        await SetFactsAsync(world, exam);
        var cleared = Of(await RankingAsync(world), exam);

        Assert.Equal(9, cleared.GetProperty("tier").GetInt32());
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("facts").GetProperty("graduatingStudents").ValueKind);
    }

    [Fact]
    public async Task SavingTheDetails_MakesTheExam_ButKeepsWhatThePlanningApiStoredForIt()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "MA", "KEEP");
        Assert.Equal(0, await factory.QueryDatabaseAsync(db => db.AssessmentEvent.CountAsync(a => a.PlanningElementId == exam)));
        await SetFactsAsync(world, exam, coTaught: true);
        await factory.QueryDatabaseAsync(async db =>
        {
            var facts = await db.PlanningEventFacts.SingleAsync(f => f.AssessmentEvent.PlanningElementId == exam);
            facts.HoldsJson = "[\"Hold A\"]";
            facts.AvoidDatesJson = "[\"2027-01-12\"]";
            await db.SaveChangesAsync();
            return 0;
        });

        await SetFactsAsync(world, exam, coTaught: false, large: true);

        Assert.Equal(1, await factory.QueryDatabaseAsync(db => db.AssessmentEvent.CountAsync(a => a.PlanningElementId == exam)));
        var stored = await factory.QueryDatabaseAsync(db => db.PlanningEventFacts.SingleAsync(f => f.AssessmentEvent.PlanningElementId == exam));
        Assert.False(stored.CoTaught);
        Assert.True(stored.LargeClass);
        Assert.Equal("[\"Hold A\"]", stored.HoldsJson);
        Assert.Equal("[\"2027-01-12\"]", stored.AvoidDatesJson);
    }

    [Fact]
    public async Task DetailsForAnExamThatDoesNotExist_AreRefused()
    {
        var world = await WorldAsync();

        var response = await SetFactsAsync(world, Guid.NewGuid(), coTaught: true);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("PLANNING_ELEMENT_NOT_FOUND", await response.Content.ReadAsStringAsync());
    }

    // ---------- it only informs ----------

    [Fact]
    public async Task AnExam_IsMarkedPlannedOnceItHasASession_AndCanBePlannedInAnyOrder()
    {
        var world = await WorldAsync();
        var urgent = await ExamAsync(world, "MA", "URGENT", oral: false); // tier 1
        var rest = await ExamAsync(world, "MA", "REST");                   // tier 9
        var roomId = await factory.QueryDatabaseAsync(async db =>
        {
            var room = new Room { Name = "R-" + world.Tag, Capacity = 30, CampusId = world.CampusId };
            db.Room.Add(room);
            await db.SaveChangesAsync();
            return room.Id;
        });
        var plan = await world.Client.PostAsJsonAsync("/api/v1/schedules", new { name = "Plan " + world.Tag });
        var planId = (await plan.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        // The lowest-priority exam first, while the most urgent one is still unplanned.
        var booked = await world.Client.PostAsJsonAsync($"/api/v1/schedules/{planId}/sessions", new
        {
            planningElementId = rest, examDate = "2027-01-11", startTime = "09:00", endTime = "12:00", roomId
        });

        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var ranking = await RankingAsync(world);
        Assert.True(Of(ranking, rest).GetProperty("planned").GetBoolean());
        Assert.False(Of(ranking, urgent).GetProperty("planned").GetBoolean());
        Assert.Equal(1, Of(ranking, urgent).GetProperty("tier").GetInt32());
    }
}
