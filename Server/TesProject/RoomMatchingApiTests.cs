using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;

namespace TesProject;

// Room matching (GET /rooms/matching) and booking online exams without a room, over HTTP.
// Every test makes its own campus, rooms, exams and plan.
public sealed class RoomMatchingApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Day = "2027-01-11"; // a Monday
    private const string NextDay = "2027-01-12";
    private const string OnSite = "Software - VIA University College, Campus Horsens";
    private const string Online = "Software - VIA University College, Campus Horsens (online)";

    private sealed record World(HttpClient Client, int PlanId, int CampusId, int RoomId, int OtherRoomId, string Tag);

    private async Task<World> WorldAsync()
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = ApiFactory.PlannerEmail, password = ApiFactory.Password });
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());

        var tag = Guid.NewGuid().ToString("N")[..8];
        var (campusId, roomId, otherRoomId) = await factory.QueryDatabaseAsync(async db =>
        {
            var campus = new Campus { Name = "C-" + tag };
            var room = new Room { Name = "A-" + tag, Capacity = 40, Campus = campus };
            var other = new Room { Name = "B-" + tag, Capacity = 20, Campus = campus };
            db.AddRange(room, other);
            await db.SaveChangesAsync();
            return (campus.Id, room.Id, other.Id);
        });

        var plan = await client.PostAsJsonAsync("/api/v1/schedules", new { name = "Plan " + tag });
        plan.EnsureSuccessStatusCode();
        var planId = (await plan.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        return new World(client, planId, campusId, roomId, otherRoomId, tag);
    }

    private Task<Guid> ExamAsync(World world, string name, string offering = OnSite, int students = 0, int reported = 0) =>
        factory.QueryDatabaseAsync(async db =>
        {
            var element = new PlanningEducationElement
            {
                Id = Guid.NewGuid(), Name = name, Nickname = name, ECTS = 5,
                ActivityOffering = offering, ExecutionElementCount = reported,
                Course = new Course { SueCode = name + world.Tag, Prefix = "IT", Name = name, ECTS = 5 },
                CampusId = world.CampusId
            };
            db.PlanningEducationElement.Add(element);

            var next = await db.Student.MaxAsync(s => (int?)s.Id) ?? 0;
            for (var i = 1; i <= students; i++)
            {
                db.Student.Add(new Student
                {
                    Id = next + i, SourceStudentId = next + i,
                    User = new User { Name = "S", Email = $"{Guid.NewGuid():N}@students.invalid", Role = Role.Student }
                });
                db.Enrollment.Add(new Enrollment { StudentId = next + i, PlanningElementId = element.Id, Hold = "H" });
            }

            await db.SaveChangesAsync();
            return element.Id;
        });

    private static Task<HttpResponseMessage> BookAsync(World world, Guid exam, int? roomId, string day = Day) =>
        world.Client.PostAsJsonAsync($"/api/v1/schedules/{world.PlanId}/sessions", new
        {
            planningElementId = exam, examDate = day, startTime = "09:00", endTime = "12:00", roomId
        });

    private static async Task<JsonElement> BookedAsync(World world, Guid exam, int? roomId)
    {
        var response = await BookAsync(world, exam, roomId);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> ChangeAsync(World world, JsonElement session, object change) =>
        world.Client.PatchAsJsonAsync($"/api/v1/schedules/{world.PlanId}/sessions/{session.GetProperty("id").GetInt32()}", change);

    private static Task<JsonElement> MatchingAsync(World world, Guid exam, string day = Day, int? excludeSessionId = null) =>
        world.Client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/rooms/matching?planningElementId={exam}&date={day}" +
            (excludeSessionId is null ? "" : $"&excludeSessionId={excludeSessionId}"));

    private static List<int> FreeRooms(JsonElement matching) =>
        matching.GetProperty("availableRoomIds").EnumerateArray().Select(i => i.GetInt32()).ToList();

    private async Task<int> SessionCountAsync(World world) =>
        await factory.QueryDatabaseAsync(db => db.ExamSession.CountAsync(s => s.ScheduleId == world.PlanId));

    // ---------- matching ----------

    [Fact]
    public async Task Matching_GivesTheCampusTheStudentCountsAndTheRooms()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "MATH", students: 2, reported: 5);

        var matching = await MatchingAsync(world, exam);

        Assert.Equal(world.CampusId, matching.GetProperty("campusId").GetInt32());
        Assert.Equal("C-" + world.Tag, matching.GetProperty("campus").GetString());
        Assert.False(matching.GetProperty("isVirtual").GetBoolean());
        Assert.Equal(2, matching.GetProperty("registeredStudentCount").GetInt32());
        Assert.Equal(5, matching.GetProperty("reportedRegistrationCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, matching.GetProperty("assignedStudentCount").ValueKind);

        var room = matching.GetProperty("rooms").EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == world.RoomId);
        Assert.Equal("A-" + world.Tag, room.GetProperty("name").GetString());
        Assert.Equal(40, room.GetProperty("capacity").GetInt32());
        Assert.Equal(world.CampusId, room.GetProperty("campusId").GetInt32());
    }

    [Fact]
    public async Task Matching_ABookedRoomIsNotFreeThatDay_ButStillListed()
    {
        var world = await WorldAsync();
        var first = await ExamAsync(world, "ONE");
        var second = await ExamAsync(world, "TWO");
        await BookedAsync(world, first, world.RoomId);

        var sameDay = await MatchingAsync(world, second);
        var nextDay = await MatchingAsync(world, second, NextDay);

        Assert.DoesNotContain(world.RoomId, FreeRooms(sameDay));
        Assert.Contains(world.OtherRoomId, FreeRooms(sameDay));
        Assert.Contains(sameDay.GetProperty("rooms").EnumerateArray(), r => r.GetProperty("id").GetInt32() == world.RoomId);
        Assert.Contains(world.RoomId, FreeRooms(nextDay));
    }

    [Fact]
    public async Task Matching_WhenEditing_TheExamsOwnBookingDoesNotCount()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "EDIT");
        var session = await BookedAsync(world, exam, world.RoomId);

        var matching = await MatchingAsync(world, exam, excludeSessionId: session.GetProperty("id").GetInt32());

        Assert.Contains(world.RoomId, FreeRooms(matching));
    }

    [Theory]
    [InlineData(OnSite, false)]
    [InlineData(Online, true)]
    [InlineData("Software - VIA University College, Campus Horsens (E-læring)", true)]
    public async Task Matching_KnowsWhichExamsAreOnline(string offering, bool online)
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "KIND", offering);

        var matching = await MatchingAsync(world, exam);

        Assert.Equal(online, matching.GetProperty("isVirtual").GetBoolean());
    }

    [Fact]
    public async Task Matching_AnUnknownExamOrAMissingDate_IsRefused()
    {
        var world = await WorldAsync();

        var unknown = await world.Client.GetAsync($"/api/v1/rooms/matching?planningElementId={Guid.NewGuid()}&date={Day}");
        var noDate = await world.Client.GetAsync($"/api/v1/rooms/matching?planningElementId={Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noDate.StatusCode);
    }

    // ---------- online exams need no room ----------

    [Fact]
    public async Task AnOnlineExam_CanBeBookedWithoutARoom_AndShowsInThePlan()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "WEB", Online);

        var session = await BookedAsync(world, exam, roomId: null);
        var plan = await world.Client.GetFromJsonAsync<JsonElement>($"/api/v1/schedules/{world.PlanId}");

        Assert.Equal(JsonValueKind.Null, session.GetProperty("roomId").ValueKind);
        Assert.Equal(JsonValueKind.Null, session.GetProperty("roomName").ValueKind);
        Assert.Equal(world.CampusId, session.GetProperty("campusId").GetInt32());
        Assert.Single(plan.GetProperty("sessions").EnumerateArray());
    }

    [Fact]
    public async Task AnOnlineExam_CanStillBeGivenARoom()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "WEBROOM", Online);

        var session = await BookedAsync(world, exam, world.RoomId);

        Assert.Equal(world.RoomId, session.GetProperty("roomId").GetInt32());
    }

    [Fact]
    public async Task AnOnSiteExam_WithoutARoom_IsRefused_AndNothingIsSaved()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "HERE");

        var response = await BookAsync(world, exam, roomId: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Only an online exam", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, await SessionCountAsync(world));
    }

    [Fact]
    public async Task TheRoomOfAnOnlineExam_CanBeTakenAway_AndIsFreeAgain()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "GIVEBACK", Online);
        var other = await ExamAsync(world, "WAITING");
        var session = await BookedAsync(world, exam, world.RoomId);

        var response = await ChangeAsync(world, session, new { removeRoom = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, changed.GetProperty("roomId").ValueKind);
        Assert.Contains(world.RoomId, FreeRooms(await MatchingAsync(world, other)));
    }

    [Fact]
    public async Task TheRoomOfAnOnSiteExam_CannotBeTakenAway()
    {
        var world = await WorldAsync();
        var exam = await ExamAsync(world, "KEEP");
        var session = await BookedAsync(world, exam, world.RoomId);

        var response = await ChangeAsync(world, session, new { removeRoom = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var plan = await world.Client.GetFromJsonAsync<JsonElement>($"/api/v1/schedules/{world.PlanId}");
        Assert.Equal(world.RoomId, plan.GetProperty("sessions")[0].GetProperty("roomId").GetInt32());
    }

    [Fact]
    public async Task ASessionWithoutARoom_CanBeEdited_ButNeedsARoomToBecomeAnOnSiteExam()
    {
        var world = await WorldAsync();
        var online = await ExamAsync(world, "SOFT", Online);
        var onSite = await ExamAsync(world, "HARD");
        var session = await BookedAsync(world, online, roomId: null);

        var renamed = await ChangeAsync(world, session, new { groupLabel = "Group A" });
        var withoutRoom = await ChangeAsync(world, session, new { planningElementId = onSite });
        var withRoom = await ChangeAsync(world, session, new { planningElementId = onSite, roomId = world.RoomId });

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, withoutRoom.StatusCode);
        Assert.Equal(HttpStatusCode.OK, withRoom.StatusCode);
    }
}
