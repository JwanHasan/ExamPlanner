using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;

namespace TesProject;

// Overlap flags and teacher assignment, over HTTP. Every test makes its own plan, exams and people.
public sealed class OverlapApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Day = "2027-01-11"; // a Monday
    private const string NextDay = "2027-01-12";

    private sealed record World(HttpClient Client, int PlanId, int RoomId, string Tag);

    private async Task<World> WorldAsync()
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = ApiFactory.PlannerEmail, password = ApiFactory.Password });
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());

        var tag = Guid.NewGuid().ToString("N")[..8];
        var roomId = await factory.QueryDatabaseAsync(async db =>
        {
            var room = new Room { Name = "R-" + tag, Capacity = 40, Campus = new Campus { Name = "C-" + tag } };
            db.Room.Add(room);
            await db.SaveChangesAsync();
            return room.Id;
        });

        var plan = await client.PostAsJsonAsync("/api/v1/schedules", new { name = "Plan " + tag });
        plan.EnsureSuccessStatusCode();
        var planId = (await plan.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        return new World(client, planId, roomId, tag);
    }

    // A planning element with the given students enrolled.
    private Task<Guid> ExamAsync(World world, string name, params int[] students) =>
        factory.QueryDatabaseAsync(async db =>
        {
            var element = new PlanningEducationElement
            {
                Id = Guid.NewGuid(), Name = name, Nickname = name, ECTS = 5,
                Course = new Course { SueCode = name + world.Tag, Prefix = "IT", Name = name, ECTS = 5 },
                Campus = await db.Campuses.FirstAsync(c => c.Name == "C-" + world.Tag)
            };
            db.PlanningEducationElement.Add(element);
            foreach (var student in students)
                db.Enrollment.Add(new Enrollment { StudentId = student, PlanningElementId = element.Id, Hold = "H" });
            await db.SaveChangesAsync();
            return element.Id;
        });

    private Task<int> StudentAsync(string name) =>
        factory.QueryDatabaseAsync(async db =>
        {
            var id = (await db.Student.MaxAsync(s => (int?)s.Id) ?? 0) + 1;
            db.Student.Add(new Student
            {
                Id = id, SourceStudentId = id,
                User = new User { Name = name, Email = $"{Guid.NewGuid():N}@students.invalid", Role = Role.Student }
            });
            await db.SaveChangesAsync();
            return id;
        });

    private static async Task<int> TeacherAsync(World world, string name)
    {
        var response = await world.Client.PostAsJsonAsync("/api/v1/teachers",
            new { name, email = $"{name.ToLower()}.{world.Tag}@via.dk" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static Task<HttpResponseMessage> BookAsync(World world, Guid exam, string start, string end,
        string day = Day, int[]? teachers = null) =>
        world.Client.PostAsJsonAsync($"/api/v1/schedules/{world.PlanId}/sessions", new
        {
            planningElementId = exam, examDate = day, startTime = start, endTime = end,
            roomId = world.RoomId, teacherIds = teachers
        });

    private static async Task<JsonElement> BookedAsync(World world, Guid exam, string start, string end,
        string day = Day, int[]? teachers = null)
    {
        var response = await BookAsync(world, exam, start, end, day, teachers);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<List<JsonElement>> OverlapsAsync(World world) =>
        (await world.Client.GetFromJsonAsync<JsonElement>($"/api/v1/schedules/{world.PlanId}/overlaps")).EnumerateArray().ToList();

    private static string[] Names(JsonElement overlap, string kind) =>
        overlap.GetProperty(kind).EnumerateArray().Select(p => p.GetProperty("name").GetString()!).ToArray();

    [Fact]
    public async Task TwoExamsOnOneDay_AreFlagged_EvenWhenTheTimesDoNotOverlap_AndBothAreSaved()
    {
        var world = await WorldAsync();
        var both = await StudentAsync("STU-BOTH");
        var one = await StudentAsync("STU-ONE");
        var math = await ExamAsync(world, "MATH", both, one);
        var web = await ExamAsync(world, "WEB", both);

        await BookedAsync(world, math, "09:00", "11:00");
        await BookedAsync(world, web, "13:00", "15:00"); // flagged, but never refused

        var overlap = Assert.Single(await OverlapsAsync(world));
        Assert.Equal(Day, overlap.GetProperty("date").GetString());
        Assert.False(overlap.GetProperty("timesOverlap").GetBoolean());
        Assert.False(overlap.GetProperty("uncertain").GetBoolean());
        Assert.Equal(["STU-BOTH"], Names(overlap, "students"));
        Assert.Empty(Names(overlap, "teachers"));
        Assert.Equal(["MATH", "WEB"], overlap.GetProperty("sessions").EnumerateArray().Select(s => s.GetProperty("nickname").GetString()!).ToArray());
    }

    [Theory]
    [InlineData("10:00", "12:00", true)]
    [InlineData("11:00", "13:00", false)] // back to back
    public async Task TimesOverlap_IsMarkedOnlyWhenTheExamsRunAtTheSameTime(string start, string end, bool expected)
    {
        var world = await WorldAsync();
        var student = await StudentAsync("STU-T");
        await BookedAsync(world, await ExamAsync(world, "A", student), "09:00", "11:00");
        await BookedAsync(world, await ExamAsync(world, "B", student), start, end);

        Assert.Equal(expected, Assert.Single(await OverlapsAsync(world)).GetProperty("timesOverlap").GetBoolean());
    }

    [Fact]
    public async Task DifferentDays_OrDifferentStudents_AreNotFlagged()
    {
        var world = await WorldAsync();
        var first = await StudentAsync("STU-A");
        var second = await StudentAsync("STU-B");
        await BookedAsync(world, await ExamAsync(world, "A", first), "09:00", "11:00");
        await BookedAsync(world, await ExamAsync(world, "B", first), "09:00", "11:00", NextDay);
        await BookedAsync(world, await ExamAsync(world, "C", second), "09:00", "11:00");

        Assert.Empty(await OverlapsAsync(world));
    }

    [Fact]
    public async Task GroupsOfOneExamTakingTurns_AreNotFlagged()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "ORAL", await StudentAsync("STU-G"));
        var teacher = await TeacherAsync(world, "Gert");
        await BookedAsync(world, exam, "09:00", "11:00", teachers: [teacher]);
        await BookedAsync(world, exam, "12:00", "14:00", teachers: [teacher]);

        Assert.Empty(await OverlapsAsync(world));
    }

    [Fact]
    public async Task ASplitExamOnTheSameDayAsAnother_IsFlaggedAsUncertain()
    {
        var world = await WorldAsync();
        var student = await StudentAsync("STU-S");
        var oral = await ExamAsync(world, "ORAL", student);
        await BookedAsync(world, oral, "09:00", "11:00");
        await BookedAsync(world, oral, "09:00", "11:00", NextDay);
        await BookedAsync(world, await ExamAsync(world, "WRITTEN", student), "13:00", "15:00");

        Assert.True(Assert.Single(await OverlapsAsync(world)).GetProperty("uncertain").GetBoolean());
    }

    [Fact]
    public async Task ATeacherWithTwoExamsOnOneDay_IsFlaggedByName()
    {
        var world = await WorldAsync();
        var teacher = await TeacherAsync(world, "Tina");
        var session = await BookedAsync(world, await ExamAsync(world, "A"), "09:00", "11:00", teachers: [teacher]);
        await BookedAsync(world, await ExamAsync(world, "B"), "13:00", "15:00", teachers: [teacher]);

        Assert.Equal("Tina", session.GetProperty("teachers")[0].GetProperty("name").GetString());
        var overlap = Assert.Single(await OverlapsAsync(world));
        Assert.Equal(["Tina"], Names(overlap, "teachers"));
        Assert.Empty(Names(overlap, "students"));
    }

    [Fact]
    public async Task StudentsAndTeachersWithTheSameExams_ShareOneEntry()
    {
        var world = await WorldAsync();
        var one = await StudentAsync("STU-2");
        var two = await StudentAsync("STU-1");
        var teacher = await TeacherAsync(world, "Tom");
        await BookedAsync(world, await ExamAsync(world, "A", one, two), "09:00", "11:00", teachers: [teacher]);
        await BookedAsync(world, await ExamAsync(world, "B", one, two), "13:00", "15:00", teachers: [teacher]);

        var overlap = Assert.Single(await OverlapsAsync(world));
        Assert.Equal(["STU-1", "STU-2"], Names(overlap, "students"));
        Assert.Equal(["Tom"], Names(overlap, "teachers"));
    }

    [Fact]
    public async Task Preview_ShowsWhatABookingWouldOverlap_AndSavesNothing()
    {
        var world = await WorldAsync();
        var student = await StudentAsync("STU-P");
        await BookedAsync(world, await ExamAsync(world, "A", student), "09:00", "11:00");
        var next = await ExamAsync(world, "B", student);

        async Task<List<JsonElement>> PreviewAsync(string day) =>
            (await (await world.Client.PostAsJsonAsync($"/api/v1/schedules/{world.PlanId}/overlaps/preview",
                new { planningElementId = next, examDate = day, startTime = "10:00", endTime = "12:00" }))
                .Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();

        var overlap = Assert.Single(await PreviewAsync(Day));
        Assert.True(overlap.GetProperty("timesOverlap").GetBoolean());
        Assert.Contains(overlap.GetProperty("sessions").EnumerateArray(), s => s.GetProperty("sessionId").GetInt32() == 0);
        Assert.Empty(await PreviewAsync(NextDay));
        Assert.Empty(await OverlapsAsync(world));
        Assert.Equal(1, await factory.QueryDatabaseAsync(db => db.ExamSession.CountAsync(x => x.ScheduleId == world.PlanId)));
    }

    [Fact]
    public async Task Preview_OfAChangedBooking_DoesNotCountTheOldOne()
    {
        var world = await WorldAsync();
        var student = await StudentAsync("STU-E");
        var exam = await ExamAsync(world, "A", student);
        var teacher = await TeacherAsync(world, "Eva"); // two bookings of one exam at one time would flag this teacher
        var session = await BookedAsync(world, exam, "09:00", "11:00", teachers: [teacher]);

        var preview = await (await world.Client.PostAsJsonAsync($"/api/v1/schedules/{world.PlanId}/overlaps/preview",
            new { sessionId = session.GetProperty("id").GetInt32(), planningElementId = exam, examDate = Day, startTime = "10:00", endTime = "12:00", teacherIds = new[] { teacher } }))
            .Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(0, preview.GetArrayLength());
    }

    [Fact]
    public async Task ChangingAnExam_ReplacesItsTeachers_AndLeavingThemOutKeepsThem()
    {
        var world = await WorldAsync();
        var anna = await TeacherAsync(world, "Anna");
        var bo = await TeacherAsync(world, "Bo");
        var session = await BookedAsync(world, await ExamAsync(world, "A"), "09:00", "11:00", teachers: [anna]);
        var url = $"/api/v1/schedules/{world.PlanId}/sessions/{session.GetProperty("id").GetInt32()}";

        async Task<string[]> PatchAsync(object change)
        {
            var response = await world.Client.PatchAsJsonAsync(url, change);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Names(await response.Content.ReadFromJsonAsync<JsonElement>(), "teachers");
        }

        Assert.Equal(["Anna", "Bo"], await PatchAsync(new { teacherIds = new[] { bo, anna, bo } }));
        Assert.Equal(["Anna", "Bo"], await PatchAsync(new { groupLabel = "Group A" }));
        Assert.Equal(["Bo"], await PatchAsync(new { teacherIds = new[] { bo } }));
        Assert.Empty(await PatchAsync(new { teacherIds = Array.Empty<int>() }));
    }

    [Fact]
    public async Task AnUnknownTeacher_IsRefused_AndNothingChanges()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "A");

        var response = await BookAsync(world, exam, "09:00", "11:00", teachers: [999_999]);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await factory.QueryDatabaseAsync(db => db.ExamSession.CountAsync(x => x.ScheduleId == world.PlanId)));
    }

    [Fact]
    public async Task Teachers_AreAddedOnce_ReuseTheirAccount_AndStudentsCannotBecomeOne()
    {
        var world = await WorldAsync();
        var email = $"new.{world.Tag}@via.dk";

        var created = await world.Client.PostAsJsonAsync("/api/v1/teachers", new { name = "New Teacher", email });
        var again = await world.Client.PostAsJsonAsync("/api/v1/teachers", new { name = "Other", email = email.ToUpperInvariant() });
        var existingAccount = await world.Client.PostAsJsonAsync("/api/v1/teachers", new { name = "Ignored", email = ApiFactory.TeacherEmail });
        var student = await world.Client.PostAsJsonAsync("/api/v1/teachers", new { name = "S", email = ApiFactory.StudentEmail });
        var invalid = await world.Client.PostAsJsonAsync("/api/v1/teachers", new { name = "S", email = "not an email" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, student.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        if (existingAccount.StatusCode == HttpStatusCode.Created) // another test may have added it already
            Assert.Equal("Test Teacher", (await existingAccount.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
        Assert.Equal(1, await factory.QueryDatabaseAsync(db => db.User.CountAsync(u => u.Email == ApiFactory.TeacherEmail)));

        var list = await world.Client.GetFromJsonAsync<JsonElement>("/api/v1/teachers");
        Assert.Contains(list.EnumerateArray(), t => t.GetProperty("email").GetString() == email);
    }
}
