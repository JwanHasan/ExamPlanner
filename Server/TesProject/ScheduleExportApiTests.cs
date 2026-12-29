using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using DatabaseConnection.model;
using ExamPlannerServer.Export;

namespace TesProject;

// The anonymized export, over HTTP. Every test uses its own year, so the plans of one test are never
// taken for the re-exam month of another.
public sealed class ScheduleExportApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int StudentId = 345678;

    private async Task<HttpClient> LoginAsync(string email = ApiFactory.PlannerEmail)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = ApiFactory.Password });
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return client;
    }

    private static ExamDay Day(int year, int month, int day, bool usable = true) =>
        new() { Date = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc), Usable = usable };

    private static PlanningEducationElement Element(string nickname, int year, Campus campus) => new()
    {
        Id = Guid.NewGuid(), Name = "WEB1 Webudvikling", Nickname = nickname, ECTS = 5, ExecutionElementCount = 7, Written = true,
        StartDate = new DateOnly(year - 1, 9, 1), EndDate = new DateOnly(year, 1, 31), GradingScale = "7-trin",
        ActivityOffering = "Software - VIA University College, Campus Horsens",
        Course = new Course { SueCode = "WEB1", Prefix = "IT", Name = "Webudvikling", ECTS = 5 }, Campus = campus
    };

    private static ExamSession Session(AssessmentEvent exam, Schedule plan, Campus campus, DateOnly date, string group = "") => new()
    {
        AssessmentEvent = exam, Schedule = plan, Campus = campus, Date = date, GroupLabel = group,
        StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(13, 0), RowVersion = Guid.NewGuid().ToString("N")
    };

    private sealed record World(int JanuaryId, int FebruaryId);

    // A January and a February plan with one exam in both, a second exam without a date,
    // and a person's name in every place where somebody can type one.
    private Task<World> WorldAsync(int year, string nickname = "IT-WEB1-A25") => factory.QueryDatabaseAsync(async db =>
    {
        var campus = new Campus { Name = "Horsens" };
        var element = Element(nickname, year, campus);
        var exam = new AssessmentEvent { PlanningEducationElement = element, Note = "Lui Larsen needs a computer" };
        var january = new Schedule { Version = "January", ExamDays = [Day(year, 1, 5), Day(year, 1, 6, usable: false), Day(year, 1, 12)] };
        var february = new Schedule { Version = "February", ExamDays = [Day(year, 2, 2), Day(year, 2, 3)] };

        var teacher = new Teacher
        {
            User = new User { Name = "Gunhild Testesen", Email = $"gunhild{year}@via.dk", Role = Role.Teacher },
            TeacherConstraints =
            [
                new TeacherConstraint { ConstraintDate = new DateOnly(year, 1, 12), ConstraintType = ConstraintType.MustToHave, Note = "Hospital" },
                new TeacherConstraint { ConstraintDate = new DateOnly(year, 2, 3), ConstraintType = ConstraintType.NiceToHave }
            ]
        };
        var student = new Student
        {
            Id = StudentId + year, SourceStudentId = StudentId + year,
            User = new User { Name = $"STU-{StudentId + year}", Email = $"stu{year}@students.invalid", Role = Role.Student }
        };

        var first = Session(exam, january, campus, new DateOnly(year, 1, 5), "Lui Larsen");
        first.Room = new Room { Name = "C05.15", Capacity = 30, Campus = campus };
        first.TeacherAssignments = [new TeacherAssignment { Teacher = teacher }];

        db.AddRange(first,
            Session(exam, january, campus, new DateOnly(year, 1, 12), "Y"),
            Session(exam, february, campus, new DateOnly(year, 2, 3)),
            Element("IT-DNP1-A25", year, campus),
            new Enrollment { StudentId = student.Id, Student = student, PlanningElementId = element.Id, PlanningEducationElement = element, Hold = "IT-WEB1X" });
        await db.SaveChangesAsync();
        return new World(january.Id, february.Id);
    });

    private static async Task<IXLWorksheet> SheetAsync(HttpClient client, int planId)
    {
        var response = await client.GetAsync($"/api/v1/schedules/{planId}/export?format=xlsx");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType?.MediaType);
        return new XLWorkbook(await response.Content.ReadAsStreamAsync()).Worksheets.Single();
    }

    private static string[] Headers(IXLWorksheet sheet) =>
        sheet.Row(1).CellsUsed().Select(c => c.GetString().ReplaceLineEndings(" ")).ToArray();

    private static string Value(IXLWorksheet sheet, string nickname, string header)
    {
        var row = sheet.Column(6).CellsUsed().Single(c => c.GetString() == nickname).Address.RowNumber;
        return sheet.Cell(row, Array.IndexOf(Headers(sheet), header) + 1).GetFormattedString();
    }

    [Fact]
    public async Task TheSheet_HasTheLayoutOfTheKrydsark()
    {
        var world = await WorldAsync(2030);
        using var client = await LoginAsync();

        var sheet = await SheetAsync(client, world.JanuaryId);

        Assert.Equal("V29", sheet.Name);
        Assert.Equal(
        [
            "Ansvarlig", "Præfix", "Sem.", "SUE", "Navn", "Kaldenavn", "Hold", "ECTS", "Antal stud.", "Startdato", "Slutdato",
            "Aktivitetsudbud", "Karakterskala", "Censur", "Eksamensform", "Samlæses med", "Eksamens-forudsætninger",
            "Varighed af eksamen", "Bemærkning (ansvarlig)", "Bemærkning (PHAA+LNOC)", "Underviser (+intern censor)", "By", "Hand in",
            ".", "Lør 5/1", "Søn 6/1", "Man 7/1", "Tirs 8/1", "Ons 9/1", "Tors 10/1", "Fre 11/1", "Lør 12/1",
            ",", "Særligt for reeksamen", "Lør 2/2", "Søn 3/2"
        ], Headers(sheet));
        Assert.Single(sheet.Tables);
    }

    [Fact]
    public async Task APlannedExam_IsMarkedOnItsDays_WithWhatTheSystemKnows()
    {
        var world = await WorldAsync(2032); // 5 January is a Monday
        using var client = await LoginAsync();

        var sheet = await SheetAsync(client, world.JanuaryId);
        string Of(string header) => Value(sheet, "IT-WEB1-A25", header);

        Assert.Equal("WEB1", Of("SUE"));
        Assert.Equal("IT-WEB1X", Of("Hold"));
        Assert.Equal("1", Of("Antal stud."));
        Assert.Equal("31-01-2032", Of("Slutdato"));
        Assert.Equal("Skriftlig", Of("Eksamensform"));
        Assert.Equal("4 timer", Of("Varighed af eksamen"));
        Assert.Equal("U01", Of("Underviser (+intern censor)"));
        Assert.Equal("", Of("Ansvarlig")); // not known, so left for the planner
        Assert.StartsWith("5/1 kl. 09.00-13.00, C05.15", Of("Bemærkning (PHAA+LNOC)"));

        Assert.Equal("x", Of("Man 5/1"));
        Assert.Equal("", Of("Tirs 6/1"));
        Assert.Equal("Y\n-U01", Of("Man 12/1").ReplaceLineEndings("\n"));
        Assert.Equal("x\n(-U01)", Of("Tirs 3/2").ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AnExamWithoutADate_IsListedAsNotPlanned()
    {
        var world = await WorldAsync(2034);
        using var client = await LoginAsync();

        var sheet = await SheetAsync(client, world.JanuaryId);

        Assert.Equal("Ikke planlagt", Value(sheet, "IT-DNP1-A25", "Bemærkning (PHAA+LNOC)"));
        Assert.Equal("7", Value(sheet, "IT-DNP1-A25", "Antal stud.")); // no enrollments: the number of the import
    }

    [Fact]
    public async Task TheReExamPlan_GivesTheSameSheet()
    {
        var world = await WorldAsync(2036);
        using var client = await LoginAsync();

        var january = await SheetAsync(client, world.JanuaryId);
        var february = await SheetAsync(client, world.FebruaryId);

        Assert.Equal(january.CellsUsed().Select(c => c.GetString()), february.CellsUsed().Select(c => c.GetString()));
    }

    [Fact]
    public async Task NothingInTheFile_PointsToAPerson()
    {
        var world = await WorldAsync(2038);
        using var client = await LoginAsync();

        var bytes = await client.GetByteArrayAsync($"/api/v1/schedules/{world.JanuaryId}/export");

        // Every part of the package, so the document properties and hidden parts are covered too.
        using var package = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
        foreach (var entry in package.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            var text = await reader.ReadToEndAsync();
            foreach (var secret in new[] { "Lui", "Larsen", "Gunhild", "Testesen", "@via.dk", "STU-", (StudentId + 2038).ToString(), "Hospital", "Test Planner" })
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(2040, "IT-WEB1 347718")]           // the student's number
    [InlineData(2042, "IT-WEB1 Gunhild Testesen")] // the teacher's name
    [InlineData(2044, "IT-WEB1 someone@via.dk")]
    public async Task APersonInImportedData_StopsTheExport(int year, string nickname)
    {
        var world = await WorldAsync(year, nickname);
        using var client = await LoginAsync();

        var response = await client.GetAsync($"/api/v1/schedules/{world.JanuaryId}/export");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("ANONYMIZATION_FAILED", body);
        Assert.DoesNotContain("Gunhild", body);
        Assert.DoesNotContain("347718", body);
    }

    [Fact]
    public async Task OnlyPlanners_CanExport()
    {
        var world = await WorldAsync(2046);
        var url = $"/api/v1/schedules/{world.JanuaryId}/export";
        using var teacher = await LoginAsync(ApiFactory.TeacherEmail);
        using var student = await LoginAsync(ApiFactory.StudentEmail);
        using var nobody = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await teacher.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await nobody.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task AnUnknownPlan_AndAnotherFormat_AreRefused()
    {
        var world = await WorldAsync(2048);
        using var client = await LoginAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/schedules/999999/export")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/schedules/{world.JanuaryId}/export?format=pdf")).StatusCode);
    }

    [Theory]
    [InlineData("Planning of ANNA1", false)] // part of a word is not a name
    [InlineData("the exam of anna berg.", true)]
    [InlineData("Anna, Berg", true)]
    [InlineData("Anna Sofie", false)]
    [InlineData("student 345678", true)]
    [InlineData("12/1", false)] // student number 12 is too short to mean anything
    public void TheGuard_ComparesWholeNamesAndIds(string text, bool found) =>
        Assert.Equal(found, new IdentityGuard(["Anna Berg", "IT"], [345678, 12]).Identifies(text));

    [Fact]
    public async Task Teachers_AreShownWithTheirInitials()
    {
        var world = await WorldAsync(2050);
        await factory.QueryDatabaseAsync(async db =>
        {
            var session = db.ExamSession.First(s => s.ScheduleId == world.JanuaryId);
            foreach (var user in new[] { new User { Name = "Kirsten Prøvesen", Email = "kpr@via.dk" }, new User { Name = "LBS", Email = "l.b@example.com" } })
            {
                var teacher = new Teacher { User = user };
                db.Add(teacher);
                await db.SaveChangesAsync();
                db.Add(new TeacherAssignment { ExamSessionId = session.Id, TeacherId = teacher.Id });
            }
            return await db.SaveChangesAsync();
        });
        using var client = await LoginAsync();

        var sheet = await SheetAsync(client, world.JanuaryId);

        Assert.Equal("U01+KPR+LBS", Value(sheet, "IT-WEB1-A25", "Underviser (+intern censor)"));
    }

    [Theory]
    [InlineData("Kirsten Prøvesen", "KPR@viauc.dk", "KPR")]
    [InlineData("LBS", "x@example.com", "LBS")]
    [InlineData("Kirsten", "kirsten@via.dk", null)]    // a first name, not initials
    [InlineData("Kirsten", "kpr@example.com", null)]   // not a VIA email
    public void Initials_ComeFromTheVIAEmailOrTheName(string name, string email, string? expected) =>
        Assert.Equal(expected, TeacherInitials.Of(name, email));
}
