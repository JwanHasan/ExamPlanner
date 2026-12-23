using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;
using static ExamPlannerServer.controller.ScheduleReviewsController;

namespace TesProject;

public sealed class ScheduleReviewsApiTests(
    ApiFactory factory
) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> Login(string email)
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

        var token = (
            await login.Content
                .ReadFromJsonAsync<System.Text.Json.JsonElement>()
        )
            .GetProperty("accessToken")
            .GetString();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                token
            );

        return client;
    }

    [Fact]
    public async Task ReviewsArePersonalAndOnlyCurrentSignOffsCount()
    {
        using var teacher =
            await Login(ApiFactory.TeacherEmail);

        using var admin =
            await Login(ApiFactory.PlannerEmail);

        using var student =
            await Login(ApiFactory.StudentEmail);

        using var anonymous =
            factory.CreateClient();

        var day = new DateOnly(2027, 1, 11);

        var id = await factory.QueryDatabaseAsync(
            async db =>
            {
                var plan = new Schedule
                {
                    Version = "January",
                    ExamDays =
                    [
                        new ExamDay
                        {
                            Date = day.ToDateTime(
                                TimeOnly.MinValue,
                                DateTimeKind.Utc
                            ),
                            Usable = true
                        }
                    ]
                };

                db.Schedule.Add(plan);

                db.Teacher.Add(
                    new Teacher
                    {
                        User = new User
                        {
                            Role = Role.Teacher,
                            Email = "other@test.dk",
                            Name = "Other"
                        },
                        ScheduleReviewss =
                        [
                            new ScheduleReview
                            {
                                Schedule = plan,
                                Remarks = "Other response"
                            }
                        ]
                    }
                );

                await db.SaveChangesAsync();

                return plan.Id;
            }
        );

        var url =
            $"/api/v1/schedules/{id}/reviews";

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync(url)).StatusCode
        );

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await student.GetAsync(url)).StatusCode
        );

        var first =
            (await teacher.GetFromJsonAsync<Board>(url))!;

        var mine = Assert.Single(first.Rows);

        Assert.Equal("pending", mine.Status);
        Assert.Empty(mine.Remarks);

        var input = new Submission(
            "flagged",
            "Move this exam",
            [
                new Flag(
                    day,
                    "unavailable",
                    "External exam"
                )
            ],
            mine.Revision,
            first.Version
        );

        var put = url + "/me";

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await admin.PutAsJsonAsync(put, input))
                .StatusCode
        );

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await student.PutAsJsonAsync(put, input))
                .StatusCode
        );

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (
                await teacher.PutAsJsonAsync(
                    put,
                    input with
                    {
                        Flags =
                        [
                            new Flag(
                                day.AddDays(1),
                                "preferAvoid",
                                ""
                            )
                        ]
                    }
                )
            ).StatusCode
        );

        Assert.Equal(
            HttpStatusCode.OK,
            (await teacher.PutAsJsonAsync(put, input))
                .StatusCode
        );

        Assert.Equal(
            HttpStatusCode.Conflict,
            (await teacher.PutAsJsonAsync(put, input))
                .StatusCode
        );

        var rows =
            (await admin.GetFromJsonAsync<Board>(url))!.Rows;

        Assert.Equal(2, rows.Length);

        var flagged = Assert.Single(
            rows,
            r => r.Status == "flagged"
        );

        Assert.Equal(
            "Move this exam",
            flagged.Remarks
        );

        Assert.Equal(
            "unavailable",
            Assert.Single(flagged.Flags).Kind
        );

        Assert.Contains(
            rows,
            r => r.Remarks == "Other response"
        );

        var approval = new Submission(
            "approved",
            "",
            [],
            flagged.Revision,
            first.Version
        );

        Assert.Equal(
            HttpStatusCode.OK,
            (await teacher.PutAsJsonAsync(put, approval))
                .StatusCode
        );

        var approved = Assert.Single(
            (await teacher.GetFromJsonAsync<Board>(url))!.Rows
        );

        Assert.Equal("approved", approved.Status);

        Assert.Empty(approved.Flags);

        await factory.QueryDatabaseAsync(
            async db =>
            {
                var plan = await db.Schedule
                    .FindAsync(id);

                Assert.False(plan!.Approved);

                db.ExamDay.Add(
                    new ExamDay
                    {
                        ScheduleId = id,
                        Usable = true,
                        Date = day.AddDays(1).ToDateTime(
                            TimeOnly.MinValue,
                            DateTimeKind.Utc
                        )
                    }
                );

                return await db.SaveChangesAsync();
            }
        );

        Assert.Equal(
            "recheck",
            Assert.Single(
                (await teacher.GetFromJsonAsync<Board>(url))!.Rows
            ).Status
        );
    }
}