namespace TesProject;

internal static class StudentWorkbook
{
    public const string RegistrationId =
        "Gennemførelsesuddannelseselement";

    public const string Student =
        "Anonymt Student-ID";

    public const string Nickname =
        "Kaldenavn (Planlægningsuddannelseselement)";

    public const string Hold = "Hold";

    public const string Attempts = "Antal forsøg";

    public static readonly string[] Headers =
    [
        "(Skal ikke ændres) Gennemførelsesuddannelseselement",
        "(Skal ikke ændres) Kontrolsum for række",
        "(Skal ikke ændres) Ændret",
        "Navn",
        "Semester",
        "Kaldenavn (Planlægningsuddannelseselement) (Planlægningsuddannelseselement)",
        "Planlægningsuddannelseselement",
        "Aktivitetsudbud (Planlægningsuddannelseselement) (Planlægningsuddannelseselement)",
        "Antal forsøg",
        "Hold",
        "Anonymt Student-ID",
        "Præfix"
    ];

    private static int _counter = 100000;

    public static object?[] ValidRow(
        Guid? id = null,
        string student = "STU-0001",
        string nickname = "KA61-BDL-S26",
        string hold = "KA61-BDL-F26",
        int attempts = 0
    )
    {
        return
        [
            (id ?? Guid.NewGuid()).ToString(),
            "checksum-abc",
            new DateTime(2026, 2, 11, 12, 24, 0),
            "BDLV6 Bæredygtig ledelse - STU-0001 - Procesøkonomi og værdikædeledelse",
            6,
            nickname,
            "BDLV6 Bæredygtig ledelse",
            "Procesøkonomi og værdikædeledelse - VIA University College, Campus Aarhus C",
            attempts,
            hold,
            student,
            "KA"
        ];
    }

    public static object?[] UniqueRow(
        Guid? id = null,
        int attempts = 0
    )
    {
        var n = Interlocked.Increment(ref _counter);

        return ValidRow(
            id,
            student: $"STU-{n:0000}",
            nickname: $"KA61-U{n}-S26",
            hold: $"KA61-U{n}-F26",
            attempts: attempts
        );
    }

    public static object?[] WithValue(
        object?[] row,
        string header,
        object? value
    )
    {
        var copy = (object?[])row.Clone();

        var index = Array.FindIndex(
            Headers,
            h => h.StartsWith(header, StringComparison.Ordinal) ||
                 h.EndsWith(header, StringComparison.Ordinal)
        );

        copy[index] = value;

        return copy;
    }

    public static MemoryStream Build(
        params object?[][] rows
    )
    {
        return TestWorkbook.Build(Headers, rows);
    }
}

public static class OpslagsarkFile
{
    public static readonly string Path =
        Environment.GetEnvironmentVariable(
            "EXAM_PLANNER_TEST_OPSLAGSARK"
        )
        ?? System.IO.Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile
            ),
            "Downloads",
            "Opslagsark til planlægning - ANONYMISERET.xlsx"
        );
}

public sealed class RealOpslagsarkFactAttribute : FactAttribute
{
    public RealOpslagsarkFactAttribute()
    {
        if (!File.Exists(OpslagsarkFile.Path))
        {
            Skip =
                $"Real Opslagsark not found at {OpslagsarkFile.Path}";
        }
    }
}

public sealed class RealBothFilesFactAttribute : FactAttribute
{
    public RealBothFilesFactAttribute()
    {
        if (!File.Exists(OpslagsarkFile.Path))
        {
            Skip =
                $"Real Opslagsark not found at {OpslagsarkFile.Path}";
        }
        else if (!File.Exists(ExcelTest.Path))
        {
            Skip =
                $"Real planning-element export not found at {ExcelTest.Path}";
        }
    }
}