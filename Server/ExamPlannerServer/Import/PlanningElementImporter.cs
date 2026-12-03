using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Import;

public class PlanningElementImporter(
    IExcelImportParser parser,
    AppDbContext db,
    ILogger<PlanningElementImporter> logger
)
{
    private sealed record ValidRow(
        ParsedPlanningEducationElementRow Row,
        PlanningEducationElement.Assessment Assessment,
        string Prefix,
        string CourseCode,
        string CampusName
    );

    private sealed record SaveResult(
        int Created,
        int Updated,
        int Unchanged,
        int CoursesCreated,
        int ClassesCreated
    );

    public async Task<ImportResponse> ImportAsync(IFormFile file)
    {
        await using var stream = file.OpenReadStream();

        var parsed = parser.Parse(stream);

        var fileProblem = parsed.Issues
            .FirstOrDefault(i => i.Row == 0);

        if (fileProblem is not null)
        {
            throw new ImportFileException(fileProblem.Message);
        }

        var issues = parsed.Issues
            .Select(i => new ImportIssue(
                "error",
                parsed.SheetName,
                i.Row,
                null,
                i.Message
            ))
            .ToList();

        var skipped = issues.Count;

        var valid = new List<ValidRow>();

        foreach (var row in parsed.Rows)
        {
            var problem = FindDatabaseProblem(
                row,
                out var assessment,
                out var prefix,
                out var courseCode,
                out var campusName
            );

            if (problem is not null)
            {
                issues.Add(new ImportIssue(
                    "error",
                    parsed.SheetName,
                    row.SourceRowNumber,
                    problem.Value.Column,
                    problem.Value.Message
                ));

                skipped++;

                continue;
            }

            valid.Add(new ValidRow(
                row,
                assessment,
                prefix!,
                courseCode!,
                campusName
            ));
        }

        var saved = await SaveAsync(valid);

        var imported =
            saved.Created +
            saved.Updated +
            saved.Unchanged;

        logger.LogInformation(
            "Import of {File}: {Created} elements created, " +
            "{Updated} updated, {Unchanged} unchanged, " +
            "{Courses} courses and {Classes} classes created, " +
            "{Skipped} rows skipped",
            file.FileName,
            saved.Created,
            saved.Updated,
            saved.Unchanged,
            saved.CoursesCreated,
            saved.ClassesCreated,
            skipped
        );

        return new ImportResponse
        {
            FileName = file.FileName,
            TotalRows = imported + skipped,
            ImportedRows = imported,
            SkippedRows = skipped,

            Created = new ImportCounts
            {
                Courses = saved.CoursesCreated,
                Classes = saved.ClassesCreated
            },

            Issues = issues
        };
    }

    private static (string Column, string Message)?
        FindDatabaseProblem(
            ParsedPlanningEducationElementRow row,
            out PlanningEducationElement.Assessment assessment,
            out string? prefix,
            out string? courseCode,
            out string campusName
        )
    {
        assessment = default;

        prefix = CourseDerivation.Prefix(row.Nickname);

        courseCode = CourseDerivation.CourseCode(row.Name);

        campusName = CourseDerivation.Campus(
            row.ActivityOffering
        );

        if (row.Ects % 1 != 0)
        {
            return (
                "ECTS",
                $"ECTS {row.Ects} has decimals, but the database stores whole numbers."
            );
        }

        if (prefix is null)
        {
            return (
                "Kaldenavn",
                $"'{row.Nickname}' does not start with a two-letter programme prefix."
            );
        }

        if (courseCode is null)
        {
            return (
                "Navn",
                $"No course code found at the start of '{row.Name}'."
            );
        }

        if (campusName.Length == 0)
        {
            return (
                "Aktivitetsudbud",
                "No campus found at the end of the text (\", Campus ...\"), and a planning element needs one."
            );
        }

        switch (row.AssessmentType.Trim().ToLowerInvariant())
        {
            case "intern":
                assessment =
                    PlanningEducationElement.Assessment.Internal;

                return null;

            case "ekstern":
                assessment =
                    PlanningEducationElement.Assessment.External;

                return null;

            default:
                return (
                    "Bedømmelsestype",
                    $"'{row.AssessmentType}' is not Intern or Ekstern."
                );
        }
    }

    private async Task<SaveResult> SaveAsync(
        List<ValidRow> valid
    )
    {
        int created = 0;
        int updated = 0;
        int unchanged = 0;
        int coursesCreated = 0;
        int classesCreated = 0;

        var ids = valid
            .Select(v => v.Row.PlanningElementId)
            .ToList();

        var existing = await db.PlanningEducationElement
            .AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id);

        var classCodes = valid
            .Select(v => v.Row.Nickname)
            .Distinct()
            .ToList();

        var classes = (
            await db.Class
                .Where(c => classCodes.Contains(c.ClassCode))
                .ToListAsync()
        )
        .GroupBy(c => c.ClassCode)
        .ToDictionary(
            g => g.Key,
            g => g.OrderBy(c => c.Id).First()
        );

        var prefixes = valid
            .Select(v => v.Prefix)
            .Distinct()
            .ToList();

        var codes = valid
            .Select(v => v.CourseCode)
            .Distinct()
            .ToList();

        var courses = (
            await db.Course
                .Where(c =>
                    prefixes.Contains(c.Prefix) &&
                    codes.Contains(c.SueCode)
                )
                .ToListAsync()
        )
        .GroupBy(c =>
            CourseDerivation.CourseKey(
                c.Prefix,
                c.SueCode
            )
        )
        .ToDictionary(
            g => g.Key,
            g => g.OrderBy(c => c.Id).First()
        );

        await using var transaction =
            await db.Database.BeginTransactionAsync();

        var campuses = (
            await db.Campuses.ToListAsync()
        )
        .GroupBy(
            c => c.Name,
            StringComparer.OrdinalIgnoreCase
        )
        .ToDictionary(
            g => g.Key,
            g => g.OrderBy(c => c.Id).First(),
            StringComparer.OrdinalIgnoreCase
        );

        foreach (var name in valid
                     .Select(v => v.CampusName)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (campuses.ContainsKey(name))
            {
                continue;
            }

            var campus = new Campus
            {
                Name = name,
                IsVirtual = false
            };

            db.Campuses.Add(campus);

            campuses[name] = campus;
        }

        await db.SaveChangesAsync();

        foreach (var item in valid)
        {
            var (
                row,
                assessment,
                prefix,
                courseCode,
                campusName
            ) = item;

            var startDate =
                DateOnly.FromDateTime(row.StartDate);

            var endDate =
                DateOnly.FromDateTime(row.EndDate);

            var modifiedAt = AsUtc(
                row.SourceModifiedAt
            );

            var campusId =
                campuses[campusName].Id;

            classes.TryGetValue(
                row.Nickname,
                out var existingClass
            );

            Course? course = null;

            if (existingClass is null)
            {
                var key = CourseDerivation.CourseKey(
                    prefix,
                    courseCode
                );

                if (!courses.TryGetValue(key, out course))
                {
                    course = new Course
                    {
                        SueCode = courseCode,
                        Prefix = prefix,

                        Name = CourseDerivation.CourseName(
                            row.Name
                        ),

                        ECTS = (int)row.Ects
                    };

                    db.Course.Add(course);

                    courses[key] = course;

                    coursesCreated++;
                }
            }

            if (!existing.TryGetValue(
                    row.PlanningElementId,
                    out var current
                ))
            {
                var element = new PlanningEducationElement
                {
                    Id = row.PlanningElementId,
                    CampusId = campusId,
                    SourceChecksum = row.SourceChecksum,
                    SourceModifiedAt = modifiedAt,
                    Name = row.Name,
                    Nickname = row.Nickname,
                    ECTS = (int)row.Ects,

                    ExecutionElementCount =
                        row.ExecutionElementCount,

                    StartDate = startDate,
                    EndDate = endDate,

                    ActivityOffering =
                        row.ActivityOffering,

                    AssessmentType = assessment,

                    CompletionAssessment =
                        row.CompletionAssessment,

                    GradingScale = row.GradingScale,

                    CombinedWrittenOral =
                        row.CombinedWrittenOral,

                    Oral = row.Oral,
                    PracticalExam = row.PracticalExam,
                    Project = row.Project,
                    Written = row.Written
                };

                if (existingClass is null)
                {
                    element.Course = course!;
                }
                else if (existingClass.CourseId != 0)
                {
                    element.CourseId =
                        existingClass.CourseId;
                }
                else
                {
                    element.Course =
                        existingClass.Course;
                }

                db.PlanningEducationElement.Add(element);

                created++;
            }
            else if (current.SourceChecksum ==
                     row.SourceChecksum)
            {
                unchanged++;
            }
            else
            {
                await db.PlanningEducationElement
                    .Where(e =>
                        e.Id == row.PlanningElementId
                    )
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(
                            e => e.CampusId,
                            campusId
                        )
                        .SetProperty(
                            e => e.SourceChecksum,
                            row.SourceChecksum
                        )
                        .SetProperty(
                            e => e.SourceModifiedAt,
                            modifiedAt
                        )
                        .SetProperty(
                            e => e.Name,
                            row.Name
                        )
                        .SetProperty(
                            e => e.Nickname,
                            row.Nickname
                        )
                        .SetProperty(
                            e => e.ECTS,
                            (int)row.Ects
                        )
                        .SetProperty(
                            e => e.ExecutionElementCount,
                            row.ExecutionElementCount
                        )
                        .SetProperty(
                            e => e.StartDate,
                            startDate
                        )
                        .SetProperty(
                            e => e.EndDate,
                            endDate
                        )
                        .SetProperty(
                            e => e.ActivityOffering,
                            row.ActivityOffering
                        )
                        .SetProperty(
                            e => e.AssessmentType,
                            assessment
                        )
                        .SetProperty(
                            e => e.CompletionAssessment,
                            row.CompletionAssessment
                        )
                        .SetProperty(
                            e => e.GradingScale,
                            row.GradingScale
                        )
                        .SetProperty(
                            e => e.CombinedWrittenOral,
                            row.CombinedWrittenOral
                        )
                        .SetProperty(
                            e => e.Oral,
                            row.Oral
                        )
                        .SetProperty(
                            e => e.PracticalExam,
                            row.PracticalExam
                        )
                        .SetProperty(
                            e => e.Project,
                            row.Project
                        )
                        .SetProperty(
                            e => e.Written,
                            row.Written
                        )
                    );

                updated++;
            }

            var classStart = AsUtc(row.StartDate);
            var classEnd = AsUtc(row.EndDate);

            if (existingClass is not null)
            {
                existingClass.NickName = row.Nickname;
                existingClass.StartDate = classStart;
                existingClass.EndDate = classEnd;

                continue;
            }

            var newClass = new Class
            {
                ClassCode = row.Nickname,
                NickName = row.Nickname,
                StartDate = classStart,
                EndDate = classEnd,
                Course = course!
            };

            db.Class.Add(newClass);

            classes[row.Nickname] = newClass;

            classesCreated++;
        }

        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return new SaveResult(
            created,
            updated,
            unchanged,
            coursesCreated,
            classesCreated
        );
    }

    private static DateTime AsUtc(DateTime value)
    {
        return DateTime.SpecifyKind(
            value,
            DateTimeKind.Utc
        );
    }
}