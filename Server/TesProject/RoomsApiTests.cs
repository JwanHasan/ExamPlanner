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
}