using DatabaseConnection.DBContext;
using DatabaseConnection.model;
using Microsoft.EntityFrameworkCore;

namespace ExamPlannerServer.Import;

public class StudentRegistrationImporter(
    IStudentRegistrationParser parser,
    AppDbContext db,
    ILogger<StudentRegistrationImporter> logger
)
{
    private sealed record MatchedRow(
        ParsedStudentRegistrationRow Row,
        Guid PlanningElementId
    );

    public async Task<ImportResponse> ImportAsync(IFormFile file)
    {
        await using var stream = file.OpenReadStream();

        var parsed = parser.Parse(stream);

        var fileProblem = parsed.Issues
            .FirstOrDefault(i => i.Row == 0);

        if (fileProblem is not null)
        {
            throw new ImportFileException(
                fileProblem.Message
            );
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

        var matched = await MatchToPlanningElementsAsync(
            parsed.Rows,
            parsed.SheetName,
            issues
        );

        skipped += parsed.Rows.Count - matched.Count;

        var (studentsCreated, enrollmentsCreated) =
            await SaveAsync(
                matched,
                parsed.SheetName,
                issues
            );

        logger.LogInformation(
            "Import of {File}: {Students} students and " +
            "{Enrollments} enrollments created, " +
            "{Rows} rows imported, {Skipped} rows skipped",
            file.FileName,
            studentsCreated,
            enrollmentsCreated,
            matched.Count,
            skipped
        );

        return new ImportResponse
        {
            FileName = file.FileName,
            TotalRows = matched.Count + skipped,
            ImportedRows = matched.Count,
            SkippedRows = skipped,

            Created = new ImportCounts
            {
                Students = studentsCreated,
                Enrollments = enrollmentsCreated
            },

            Issues = issues
        };
    }

    private async Task<List<MatchedRow>>
        MatchToPlanningElementsAsync(
            List<ParsedStudentRegistrationRow> rows,
            string sheetName,
            List<ImportIssue> issues
        )
    {
        var wanted = rows
            .Select(r =>
                r.PlanningElementNickname.ToLowerInvariant()
            )
            .Distinct()
            .ToList();

        var found = await db.PlanningEducationElement
            .AsNoTracking()
            .Where(e =>
                wanted.Contains(e.Nickname.ToLower())
            )
            .Select(e => new
            {
                e.Id,
                e.Nickname
            })
            .ToListAsync();

        var idsByNickname = found
            .GroupBy(
                e => e.Nickname,
                StringComparer.OrdinalIgnoreCase
            )
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.Id).ToList(),
                StringComparer.OrdinalIgnoreCase
            );

        var matched = new List<MatchedRow>();

        foreach (var group in rows.GroupBy(
                     r => r.PlanningElementNickname,
                     StringComparer.OrdinalIgnoreCase
                 ))
        {
            idsByNickname.TryGetValue(
                group.Key,
                out var ids
            );

            var firstRow =
                group.Min(r => r.SourceRowNumber);

            if (ids is null)
            {
                issues.Add(new ImportIssue(
                    "error",
                    sheetName,
                    firstRow,
                    StudentRegistrationParser.ColElementNickname,

                    $"No planning element with Kaldenavn " +
                    $"'{group.First().PlanningElementNickname}' " +
                    $"is in the database yet " +
                    $"({group.Count()} row(s) skipped). " +
                    "Import the planning-element export first."
                ));
            }
            else if (ids.Count > 1)
            {
                issues.Add(new ImportIssue(
                    "error",
                    sheetName,
                    firstRow,
                    StudentRegistrationParser.ColElementNickname,

                    $"'{group.First().PlanningElementNickname}' " +
                    $"matches {ids.Count} planning elements, " +
                    $"so it is unclear which one it means " +
                    $"({group.Count()} row(s) skipped)."
                ));
            }
            else
            {
                matched.AddRange(
                    group.Select(r =>
                        new MatchedRow(r, ids[0])
                    )
                );
            }
        }

        return matched
            .OrderBy(m => m.Row.SourceRowNumber)
            .ToList();
    }

    private async Task<(int Students, int Enrollments)>
        SaveAsync(
            List<MatchedRow> matched,
            string sheetName,
            List<ImportIssue> issues
        )
    {
        var byNumber = matched
            .GroupBy(m => m.Row.StudentNumber)
            .ToList();

        var numbers = byNumber
            .Select(g => g.Key)
            .ToList();

        var existing = (
            await db.Student
                .Where(s =>
                    numbers.Contains(s.SourceStudentId)
                )
                .ToListAsync()
        )
        .GroupBy(s => s.SourceStudentId)
        .ToDictionary(
            g => g.Key,
            g => g.OrderBy(s => s.Id).First()
        );

        var existingIds = existing.Values
            .Select(s => s.Id)
            .ToList();

        var enrollments = (
            await db.Enrollment
                .Where(e =>
                    existingIds.Contains(e.StudentId)
                )
                .ToListAsync()
        )
        .ToDictionary(e =>
            (e.StudentId, e.PlanningElementId)
        );

        var nextId =
            (await db.Student.MaxAsync(s => (int?)s.Id) ?? 0)
            + 1;

        int studentsCreated = 0;
        int enrollmentsCreated = 0;

        var disagreeing = new List<string>();

        foreach (var group in byNumber)
        {
            var attempts = group
                .Select(m => m.Row.AttemptNo)
                .ToList();

            var highest = attempts.Max();

            if (attempts.Distinct().Count() > 1)
            {
                disagreeing.Add(
                    group.First().Row.StudentCode
                );
            }

            if (existing.TryGetValue(
                    group.Key,
                    out var student
                ))
            {
                student.AttemptNo = highest;
            }
            else
            {
                var code =
                    group.First().Row.StudentCode;

                var user = new User
                {
                    Email =
                        $"{code.ToLowerInvariant()}@students.invalid",

                    Name = code,
                    HashedPassword = "",
                    Role = Role.Student
                };

                student = new Student
                {
                    Id = nextId++,
                    User = user,
                    SourceStudentId = group.Key,
                    AttemptNo = highest
                };

                db.Student.Add(student);

                studentsCreated++;
            }

            foreach (var m in group)
            {
                if (enrollments.TryGetValue(
                        (student.Id, m.PlanningElementId),
                        out var enrollment
                    ))
                {
                    enrollment.Hold = m.Row.Hold;

                    continue;
                }

                db.Enrollment.Add(new Enrollment
                {
                    StudentId = student.Id,
                    PlanningElementId = m.PlanningElementId,
                    Hold = m.Row.Hold
                });

                enrollmentsCreated++;
            }
        }

        if (disagreeing.Count > 0)
        {
            issues.Add(new ImportIssue(
                "warning",
                sheetName,
                0,
                "Antal forsøg",

                $"{disagreeing.Count} student(s) have different " +
                "'Antal forsøg' on different rows, and the database " +
                "keeps one number per student, so the highest was saved. " +
                $"For example: {string.Join(", ", disagreeing.Take(3))}."
            ));
        }

        await db.SaveChangesAsync();

        return (studentsCreated, enrollmentsCreated);
    }
}