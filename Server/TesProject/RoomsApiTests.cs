using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DatabaseConnection.model;
using ExamPlannerServer.Dto;

namespace TesProject;

public sealed class RoomsApiTests(
    ApiFactory factory
) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task AvailableRoomsUsesCampusNamesAndIgnoresNullRoomIds()
    {
        var date = new DateOnly(2026, 11, 23);

        var suffix = Guid.NewGuid().ToString("N");

        var campusName = "Horsens-" + suffix;

        var freeName = "Free-" + suffix;

        var freeId = await factory.QueryDatabaseAsync(
            async db =>
            {
                var campus = new Campus
                {
                    Name = campusName
                };

                var otherCampus = new Campus
                {
                    Name = "Aarhus-" + suffix
                };

                var free = new Room
                {
                    Name = freeName,
                    Capacity = 40,
                    Campus = campus
                };

                var occupied = new Room
                {
                    Name = "Occupied-" + suffix,
                    Capacity = 30,
                    Campus = campus
                };

                var other = new Room
                {
                    Name = "Other-" + suffix,
                    Capacity = 20,
                    Campus = otherCampus
                };

                var course = new Course
                {
                    Name = "Test",
                    Prefix = "IT",
                    SueCode = "ADS1"
                };

                var element = new PlanningEducationElement
                {
                    Id = Guid.NewGuid(),
                    Name = "Test",
                    Nickname = "IT-ADS1-" + suffix,
                    Course = course,
                    Campus = campus,
                    SourceModifiedAt = DateTime.UtcNow
                };

                var e = new AssessmentEvent
                {
                    PlanningEducationElement = element,
                    ExamType = ExamType.Written,
                    RequiredExamDays = 1
                };

                var schedule = new Schedule
                {
                    Version = "rooms-" + suffix
                };

                db.AddRange(
                    free,
                    occupied,
                    other,
                    e,
                    schedule
                );

                await db.SaveChangesAsync();

                db.ExamSession.AddRange(
                    new ExamSession
                    {
                        AssessmentEvent = e,
                        Schedule = schedule,
                        Campus = campus,
                        Room = occupied,
                        Date = date,
                        RowVersion = "occupied"
                    },

                    new ExamSession
                    {
                        AssessmentEvent = e,
                        Schedule = schedule,
                        Campus = campus,
                        RoomId = null,
                        Date = date,
                        RowVersion = "no-room"
                    }
                );

                await db.SaveChangesAsync();

                return free.Id;
            }
        );

        using var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",

            new
            {
                email = ApiFactory.PlannerEmail,
                password = ApiFactory.Password
            }
        );

        login.EnsureSuccessStatusCode();

        var body = await login.Content
            .ReadFromJsonAsync<JsonElement>();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",

                body.GetProperty("accessToken")
                    .GetString()
            );

        var campusQuery = Uri.EscapeDataString(
            campusName.ToUpperInvariant()
        );

        var rooms = await client
            .GetFromJsonAsync<List<AvailableRoomDto>>(
                $"/api/v1/rooms/available?date={date:yyyy-MM-dd}&campus={campusQuery}"
            );

        var room = Assert.Single(rooms!);

        Assert.Equal(freeId, room.Id);

        Assert.Equal(freeName, room.Name);

        Assert.Equal(campusName, room.Campus);

        Assert.Equal(40, room.Capacity);

        var search = Uri.EscapeDataString(
            campusName
        );

        var all = await client
            .GetFromJsonAsync<List<AvailableRoomDto>>(
                $"/api/v1/rooms/available?search={search}"
            );

        Assert.Equal(2, all!.Count);

        Assert.All(
            all,

            item => Assert.Equal(
                campusName,
                item.Campus
            )
        );
    }

    // The exam form needs these two: the room list, and "Add a new room".
    [Fact]
    public async Task APlannerAddsARoom_AndItAppearsInTheRoomList()
    {
        var campus = await AddCampusAsync();
        using var client = await PlannerAsync();

        var created = await client.PostAsJsonAsync(
            "/api/v1/rooms",
            new { name = "  C.101  ", capacity = 25, campusId = campus.Id });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var room = await created.Content.ReadFromJsonAsync<RoomDto>();
        Assert.Equal(new RoomDto(room!.Id, "C.101", 25, campus.Id, campus.Name), room);

        var all = await client.GetFromJsonAsync<List<RoomDto>>("/api/v1/rooms");
        Assert.Contains(room, all!);
    }

    [Fact]
    public async Task ARoomCannotBeAddedTwiceAtTheSameCampus()
    {
        var campus = await AddCampusAsync();
        var otherCampus = await AddCampusAsync();
        using var client = await PlannerAsync();
        await client.PostAsJsonAsync("/api/v1/rooms", new { name = "C.102", capacity = 25, campusId = campus.Id });

        var again = await client.PostAsJsonAsync("/api/v1/rooms", new { name = "c.102 ", capacity = 30, campusId = campus.Id });
        var elsewhere = await client.PostAsJsonAsync("/api/v1/rooms", new { name = "C.102", capacity = 30, campusId = otherCampus.Id });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Contains("ROOM_EXISTS", await again.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Created, elsewhere.StatusCode);
    }

    [Theory]
    [InlineData("", 20, true, HttpStatusCode.BadRequest, "INVALID_REQUEST")]
    [InlineData("C.103", 0, true, HttpStatusCode.BadRequest, "INVALID_REQUEST")]
    [InlineData("C.103", 20, false, HttpStatusCode.NotFound, "CAMPUS_NOT_FOUND")]
    public async Task ARoomWithMissingOrWrongDetails_IsRefused(
        string name, int capacity, bool campusExists, HttpStatusCode status, string code)
    {
        var campusId = campusExists ? (await AddCampusAsync()).Id : 999999;
        using var client = await PlannerAsync();

        var response = await client.PostAsJsonAsync("/api/v1/rooms", new { name, capacity, campusId });

        Assert.Equal(status, response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync());
    }

    private Task<Campus> AddCampusAsync() => factory.QueryDatabaseAsync(async db =>
    {
        var campus = new Campus { Name = "Campus-" + Guid.NewGuid().ToString("N") };
        db.Add(campus);
        await db.SaveChangesAsync();
        return campus;
    });

    private async Task<HttpClient> PlannerAsync()
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = ApiFactory.PlannerEmail, password = ApiFactory.Password });
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return client;
    }
}