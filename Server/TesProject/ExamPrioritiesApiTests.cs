using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;

namespace TesProject;

public sealed class ExamPrioritiesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> LoginAsync(string email)
    {
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new
            {
                email,
                password = ApiFactory.Password
            }
        );

        login.EnsureSuccessStatusCode();

        var body = await login.Content
            .ReadFromJsonAsync<JsonElement>();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                body.GetProperty("accessToken").GetString()
            );
        return client;
    }

    [Fact]
    public async Task PreparationAndFactsRequireAdmin()
    {
        using var anonymous = factory.CreateClient();

        using var teacher = await LoginAsync(
            ApiFactory.TeacherEmail
        );

        var url =
            "/api/v1/planning/schedules/1/priorities/prepare";

        var request = new
        {
            planningElementIds = new[] { Guid.NewGuid() }
        };

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync(
                url,
                request
            )).StatusCode
        );

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await teacher.PostAsJsonAsync(
                url,
                request
            )).StatusCode
        );

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await teacher.PutAsJsonAsync(
                "/api/v1/planning/events/1/priority-facts",
                new { coTaught = true }
            )).StatusCode
        );
    }

    [Fact]
    public async Task UnbookedExamsCanBeRankedAndFactsPersistWithoutRemovingOtherFacts()
    {
        using var client = await LoginAsync(
            ApiFactory.PlannerEmail
        );

        var seed = await factory.QueryDatabaseAsync(
            async db =>
            {
                var tag = Guid.NewGuid().ToString("N");

                var campus = new Campus
                {
                    Name = "Campus-" + tag
                };

                var oral = new PlanningEducationElement
                {
                    Id = Guid.NewGuid(),
                    Name = "Oral",
                    Nickname = "IT-ORAL-" + tag,
                    Campus = campus,
                    Oral = true,
                    Course = new Course
                    {
                        Prefix = "IT",
                        SueCode = "ORAL",
                        Name = "Oral",
                        ECTS = 5
                    }
                };

                var written = new PlanningEducationElement
                {
                    Id = Guid.NewGuid(),
                    Name = "Written",
                    Nickname = "IT-WRITTEN-" + tag,
                    Campus = campus,
                    Written = true,
                    Course = new Course
                    {
                        Prefix = "IT",
                        SueCode = "WRITTEN",
                        Name = "Written",
                        ECTS = 5
                    }
                };

                var schedule = new Schedule
                {
                    Version = "Priority-" + tag,
                    ExamDays = []
                };

                db.PlanningEducationElement.AddRange(
                    oral,
                    written
                );

                db.Schedule.Add(schedule);

                await db.SaveChangesAsync();

                return (
                    Id: schedule.Id,
                    OralId: oral.Id,
                    WrittenId: written.Id
                );
            }
        );

        var url =
            $"/api/v1/planning/schedules/{seed.Id}/priorities/prepare";

        async Task<JsonElement[]> RankAsync()
        {
            var response = await client.PostAsJsonAsync(
                url,
                new
                {
                    planningElementIds = new[]
                    {
                        seed.OralId,
                        seed.WrittenId,
                        seed.OralId
                    }
                }
            );

            response.EnsureSuccessStatusCode();

            return (await response.Content
                    .ReadFromJsonAsync<JsonElement>())
                .EnumerateArray()
                .ToArray();
        }

        static int Tier(JsonElement row) =>
            row.GetProperty("priority")
                .GetProperty("priorityTier")
                .GetInt32();

        var initial = await RankAsync();

        Assert.Equal(2, initial.Length);
        Assert.Equal(1, Tier(initial[0]));
        Assert.Equal(9, Tier(initial[1]));
        Assert.Equal(
            JsonValueKind.Null,
            initial[1]
                .GetProperty("facts")
                .GetProperty("coTaught")
                .ValueKind
        );

        var eventId = initial[1]
            .GetProperty("priority")
            .GetProperty("eventId")
            .GetInt32();

        await factory.QueryDatabaseAsync(async db =>
        {
            db.PlanningEventFacts.Add(
                new PlanningEventFacts
                {
                    AssessmentEventId = eventId,
                    HoldsJson = "[\"H1\"]",
                    AvoidWeekdaysJson = "[1]",
                    AvoidDatesJson = "[\"2027-01-11\"]"
                }
            );
            return await db.SaveChangesAsync();
        });

        async Task CheckTierAsync(
            bool? shared,
            bool? small,
            bool? graduating,
            bool? large,
            int expected
        )
        {
            var response = await client.PutAsJsonAsync(
                $"/api/v1/planning/events/{eventId}/priority-facts",
                new
                {
                    coTaught = shared,
                    smallSemester = small,
                    graduatingStudents = graduating,
                    largeClass = large
                }
            );

            Assert.Equal(
                HttpStatusCode.NoContent,
                response.StatusCode
            );

            var ranked = await RankAsync();

            Assert.Equal(1, Tier(ranked[0]));
            Assert.Equal(expected, Tier(ranked[1]));

            Assert.Equal(
                eventId,
                ranked[1]
                    .GetProperty("priority")
                    .GetProperty("eventId")
                    .GetInt32()
            );
        }

        await CheckTierAsync(true, true, true, true, 5);
        await CheckTierAsync(false, true, true, true, 6);
        await CheckTierAsync(false, false, true, true, 7);
        await CheckTierAsync(false, false, false, true, 8);
        await CheckTierAsync(null, false, false, false, 9);

        var saved = await factory.QueryDatabaseAsync(
            db => db.PlanningEventFacts.SingleAsync(
                f => f.AssessmentEventId == eventId
            )
        );

        Assert.Null(saved.CoTaught);
        Assert.False(saved.SmallSemester);
        Assert.False(saved.GraduatingStudents);
        Assert.False(saved.LargeClass);
        Assert.Equal("[\"H1\"]", saved.HoldsJson);
        Assert.Equal("[1]", saved.AvoidWeekdaysJson);
        Assert.Equal("[\"2027-01-11\"]", saved.AvoidDatesJson);

        Assert.Equal(
            2,
            await factory.QueryDatabaseAsync(
                db => db.AssessmentEvent.CountAsync(
                    e => e.PlanningElementId == seed.OralId ||
                         e.PlanningElementId == seed.WrittenId
                )
            )
        );

        Assert.Equal(
            0,
            await factory.QueryDatabaseAsync(
                db => db.ExamSession.CountAsync(
                    s => s.ScheduleId == seed.Id
                )
            )
        );
    }
}