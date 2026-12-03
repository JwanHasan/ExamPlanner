using DatabaseConnection.model;
using ExamPlannerServer.Import;
using ExamPlannerServer.Planning;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace TesProject;

public sealed class PlanningImportIntegrationTests
{
    private static async Task<ImportResponse> ImportAsync(
        TestDatabase test,
        Stream workbook,
        string name
    )
    {
        await using var db = test.NewContext();

        return await TestServices.ImportService(db)
            .ImportAsync(
                new FormFile(
                    workbook,
                    0,
                    workbook.Length,
                    "file",
                    name
                )
            );
    }

    [Fact]
    public async Task ImportedStudentsDriveConflictsPriorityAndCacheRefresh()
    {
        await using var test =
            await TestDatabase.CreateAsync(DbKind.Sqlite);

        var firstId = Guid.NewGuid();

        var secondId = Guid.NewGuid();

        const string firstName = "IT-ADS1-A25";

        const string secondName = "IT-DBS1-A25";

        // Import two planning education elements.

        using (var export = TestWorkbook.Build(
            TestWorkbook.ValidRow(
                firstId,
                firstName,
                "ADS1 Algorithms"
            ),

            TestWorkbook.ValidRow(
                secondId,
                secondName,
                "DBS1 Databases"
            )
        ))
        {
            var imported = await ImportAsync(
                test,
                export,
                "export.xlsx"
            );

            Assert.Equal(2, imported.ImportedRows);

            Assert.Empty(imported.Issues);
        }

        // Import two different students on different exams.

        using (var registrations = StudentWorkbook.Build(
            StudentWorkbook.ValidRow(
                student: "STU-0001",
                nickname: firstName
            ),

            StudentWorkbook.ValidRow(
                student: "STU-0002",
                nickname: secondName
            )
        ))
        {
            var imported = await ImportAsync(
                test,
                registrations,
                "opslagsark.xlsx"
            );

            Assert.Equal(
                2,
                imported.Created.Enrollments
            );

            Assert.Empty(imported.Issues);
        }

        var day = new DateOnly(2026, 11, 23);

        int scheduleId;
        int firstEventId;
        int secondEventId;
        int campusId;
        int plannerId;

        // Create the assessment events and schedule.

        await using (var db = test.NewContext())
        {
            var first = new AssessmentEvent
            {
                PlanningElementId = firstId,
                ExamType = ExamType.Written,
                RequiredExamDays = 1
            };

            var second = new AssessmentEvent
            {
                PlanningElementId = secondId,
                ExamType = ExamType.Written,
                RequiredExamDays = 1
            };

            var schedule = new Schedule
            {
                Version = "import-integration",

                ExamDays =
                [
                    new ExamDay
                    {
                        Date = day.ToDateTime(
                            TimeOnly.MinValue,
                            DateTimeKind.Utc
                        ),

                        ExamDayType = ExamDayType.Ordinary,

                        Usable = true
                    }
                ]
            };

            var planner = new User
            {
                Name = "Integration Planner",

                Email = "integration@test.invalid",

                Role = Role.Admin
            };

            db.AddRange(
                first,
                second,
                schedule,
                planner
            );

            await db.SaveChangesAsync();

            scheduleId = schedule.Id;

            firstEventId = first.Id;

            secondEventId = second.Id;

            plannerId = planner.Id;

            campusId = await db.PlanningEducationElement
                .Where(e => e.Id == firstId)
                .Select(e => e.CampusId)
                .SingleAsync();
        }

        var ids = new[]
        {
            firstEventId,
            secondEventId
        };

        var cache = new ClashMapCache();

        var conflicts = new ConflictService(cache);

        var priority = new PriorityService(cache);

        // Both exams take place at the same time.

        var request = new EditRequest(
            ids,

            [
                new SessionChange(
                    null,
                    null,
                    false,
                    firstEventId,
                    campusId,
                    null,
                    day,
                    new TimeOnly(9, 0),
                    new TimeOnly(11, 0),
                    "",
                    false
                ),

                new SessionChange(
                    null,
                    null,
                    false,
                    secondEventId,
                    campusId,
                    null,
                    day,
                    new TimeOnly(9, 0),
                    new TimeOnly(11, 0),
                    "",
                    false
                )
            ]
        );

        // There should not yet be a student overlap.

        await using (var db = test.NewContext())
        {
            var service = new PlanningService(
                db,
                conflicts,
                priority
            );

            var before = await service.EditAsync(
                scheduleId,
                request,
                plannerId,
                true,
                default
            );

            Assert.DoesNotContain(
                before.Conflicts,

                c => c.RuleKey == "student-double"
            );

            Assert.All(
                await service.RankAsync(
                    scheduleId,
                    ids,
                    default
                ),

                item =>
                {
                    Assert.Equal(1, item.StudentCount);

                    Assert.Equal(0, item.ClashCount);
                }
            );
        }

        // Register the first student for the second exam as well.

        using (var more = StudentWorkbook.Build(
            StudentWorkbook.ValidRow(
                student: "STU-0001",
                nickname: secondName
            )
        ))
        {
            var imported = await ImportAsync(
                test,
                more,
                "opslagsark.xlsx"
            );

            Assert.Equal(
                0,
                imported.Created.Students
            );

            Assert.Equal(
                1,
                imported.Created.Enrollments
            );

            Assert.Empty(imported.Issues);
        }

        // The existing clash map must refresh to reflect the new registration.

        await using (var db = test.NewContext())
        {
            var service = new PlanningService(
                db,
                conflicts,
                priority
            );

            var studentId = await db.Student
                .Where(s => s.SourceStudentId == 1)
                .Select(s => s.Id)
                .SingleAsync();

            var result = await service.CheckAsync(
                scheduleId,
                ids,
                default
            );

            var conflict = Assert.Single(
                result.Conflicts,

                c => c.RuleKey == "student-double"
            );

            Assert.Equal(
                new[] { studentId },

                conflict.AffectedStudentIds
            );

            Assert.False(conflict.Possible);

            var ranked = await service.RankAsync(
                scheduleId,
                ids,
                default
            );

            Assert.Equal(
                new[]
                {
                    secondEventId,
                    firstEventId
                },

                ranked.Select(x => x.EventId)
            );

            Assert.Equal(
                new[] { 2, 1 },

                ranked.Select(x => x.StudentCount)
            );

            Assert.All(
                ranked,

                item => Assert.Equal(1, item.ClashCount)
            );
        }
    }
}