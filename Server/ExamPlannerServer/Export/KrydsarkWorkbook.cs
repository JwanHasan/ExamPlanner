using ClosedXML.Excel;

namespace ExamPlannerServer.Export;

// Draws the planners' cross sheet ("Krydsark - Eksamensplanlægning V25.xlsx"): one row per exam, then a column
// per exam day, a black divider, and a column per re-exam day.
// The layout is made here instead of copied from a template file, because the original workbook holds the names
// of real people, also in its hidden parts.
public static class KrydsarkWorkbook
{
    private static readonly XLColor HeaderBlue = XLColor.FromHtml("#4E95D9");
    private static readonly XLColor ExamDayGreen = XLColor.FromHtml("#92D050");
    private static readonly XLColor ReExamPurple = XLColor.FromHtml("#E59EDD");
    private static readonly XLColor CourseCodeGreen = XLColor.FromHtml("#D9F2D0");
    private static readonly XLColor ClosedGrey = XLColor.FromHtml("#808080");
    private static readonly XLColor MissingBlue = XLColor.FromHtml("#00B0F0");

    private const string ExamForms =
        "\"Mundtlig, Skriftlig, Gennemførelse, Praktisk prøve, Projekt, Kombineret skriftlig og mundtlig, Multiple choice test\"";

    private static readonly string[] DayNames = ["Søn", "Man", "Tirs", "Ons", "Tors", "Fre", "Lør"];

    private static readonly (string Header, double Width, Func<ScheduleExportRow, XLCellValue> Value)[] Columns =
    [
        ("Ansvarlig", 10.5, _ => Blank.Value),
        ("Præfix", 8.4, r => r.Prefix),
        ("Sem.", 7.4, r => r.Semester is int semester ? semester : Blank.Value),
        ("SUE", 7.1, r => r.CourseCode),
        ("Navn", 20.6, r => r.Name),
        ("Kaldenavn", 20.8, r => r.Nickname),
        ("Hold", 21.8, r => Text(r.Holds)),
        ("ECTS", 7.4, r => r.Ects),
        ("Antal stud.", 10.2, r => int.TryParse(r.StudentCounts, out var count) ? count : r.StudentCounts),
        ("Startdato", 13, r => r.StartDate.ToDateTime(TimeOnly.MinValue)),
        ("Slutdato", 13, r => r.EndDate.ToDateTime(TimeOnly.MinValue)),
        ("Aktivitetsudbud", 16.6, r => r.ActivityOffering),
        ("Karakterskala", 17, r => r.GradingScale),
        ("Censur", 8.9, r => r.Assessment),
        ("Eksamensform", 13.5, r => Text(r.ExamForm)),
        ("Samlæses med", 11.5, r => Text(r.CoTaught)),
        ("Eksamens-forudsætninger", 13.1, _ => Blank.Value),
        ("Varighed af eksamen", 20.1, r => Text(r.Duration)),
        ("Bemærkning (ansvarlig)", 15.1, r => r.Note),
        ("Bemærkning (PHAA+LNOC)", 24, r => r.PlanningNote),
        ("Underviser (+intern censor)", 16.1, r => Text(r.Teachers)),
        ("By", 16.2, r => r.City),
        ("Hand in", 11, r => Text(r.HandIn))
    ];

    public static readonly int NicknameColumn = Array.FindIndex(Columns, c => c.Header == "Kaldenavn") + 1;

    public static XLWorkbook Build(ScheduleExportData data)
    {
        var workbook = new XLWorkbook();
        workbook.Properties.Author = "ExamPlanner";
        workbook.Style.Font.FontName = "Aptos Narrow";
        workbook.Style.Font.FontSize = 12;

        var sheet = workbook.AddWorksheet(data.Season);
        var lastRow = Math.Max(data.Rows.Count, 1) + 1; // an Excel table needs at least one row

        for (var i = 0; i < Columns.Length; i++)
        {
            Header(sheet, i + 1, Columns[i].Header, Columns[i].Width, HeaderBlue);
            for (var row = 0; row < data.Rows.Count; row++)
                sheet.Cell(row + 2, i + 1).Value = Columns[i].Value(data.Rows[row]);
        }

        // The calendar: divider, exam days, divider, remark, re-exam days.
        var column = Columns.Length + 1;
        var dividers = new List<int> { column };
        Header(sheet, column++, ".", 9, XLColor.Black);

        var dayColumns = new Dictionary<DateOnly, int>();
        foreach (var day in data.ExamDays)
        {
            dayColumns[day] = column;
            var weekend = IsWeekend(day);
            Header(sheet, column++, DayHeader(day), weekend ? 5 : 5.5, weekend ? HeaderBlue : ExamDayGreen);
        }

        dividers.Add(column);
        Header(sheet, column++, ",", 9, XLColor.Black);
        Header(sheet, column++, "Særligt for reeksamen", 12, XLColor.NoColor);

        foreach (var day in data.ReExamDays)
        {
            dayColumns[day] = column;
            Header(sheet, column++, DayHeader(day), IsWeekend(day) ? 5 : 5.5, ReExamPurple);
        }

        var lastColumn = column - 1;

        for (var row = 0; row < data.Rows.Count; row++)
            foreach (var (day, text) in data.Rows[row].Days)
                sheet.Cell(row + 2, dayColumns[day]).Value = text;

        // Styling, per area.
        var all = sheet.Range(1, 1, lastRow, lastColumn);
        all.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        all.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        var body = sheet.Range(2, 1, lastRow, lastColumn);
        body.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        body.Style.Alignment.WrapText = true;

        Body(sheet, ColumnOf("SUE"), lastRow).Style.Fill.BackgroundColor = CourseCodeGreen;
        Body(sheet, ColumnOf("Startdato"), lastRow).Style.DateFormat.Format = "dd-mm-yyyy";
        Body(sheet, ColumnOf("Slutdato"), lastRow).Style.DateFormat.Format = "dd-mm-yyyy";
        foreach (var divider in dividers) Body(sheet, divider, lastRow).Style.Fill.BackgroundColor = XLColor.Black;
        foreach (var (day, number) in dayColumns)
            if (IsWeekend(day) || data.ClosedDays.Contains(day))
                Body(sheet, number, lastRow).Style.Fill.BackgroundColor = ClosedGrey;

        // An empty cell in the exam's own columns is something that still has to be filled in.
        sheet.Range(2, 1, lastRow, Columns.Length).AddConditionalFormat().WhenIsBlank().Fill.SetBackgroundColor(MissingBlue);

        var forms = Body(sheet, ColumnOf("Eksamensform"), lastRow).CreateDataValidation();
        forms.List(ExamForms, true);

        var table = all.CreateTable("Krydsark");
        table.Theme = XLTableTheme.TableStyleMedium2;

        sheet.Row(1).Height = 47.25;
        sheet.SheetView.Freeze(1, ColumnOf("Hold"));
        sheet.SheetView.ZoomScale = 70;

        return workbook;
    }

    private static int ColumnOf(string header) => Array.FindIndex(Columns, c => c.Header == header) + 1;

    private static IXLRange Body(IXLWorksheet sheet, int column, int lastRow) => sheet.Range(2, column, lastRow, column);

    private static void Header(IXLWorksheet sheet, int column, string text, double width, XLColor fill)
    {
        var cell = sheet.Cell(1, column);
        cell.Value = text;
        cell.Style.Fill.BackgroundColor = fill;
        cell.Style.Font.FontColor = fill.Equals(HeaderBlue) ? XLColor.White : XLColor.Black;
        cell.Style.Font.Bold = false;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        cell.Style.Alignment.WrapText = true;
        sheet.Column(column).Width = width;
    }

    private static string DayHeader(DateOnly day) => $"{DayNames[(int)day.DayOfWeek]}\n{day.Day}/{day.Month}";

    private static bool IsWeekend(DateOnly day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    private static XLCellValue Text(string? value) => value is null ? Blank.Value : value;
}
