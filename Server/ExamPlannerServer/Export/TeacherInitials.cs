using System.Text.RegularExpressions;

namespace ExamPlannerServer.Export;

// The staff initials the planners use in the Krydsark, such as "KRJ". The system has no field for them, but a VIA
// email starts with them (krj@via.dk), and some teachers are saved with their initials as their name.
public static class TeacherInitials
{
    private static readonly Regex InName = new(@"^\p{Lu}{2,4}$", RegexOptions.Compiled);
    private static readonly Regex InEmail = new(@"^([a-zæøå]{2,4})@(via|viauc)\.dk$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Null when neither shows any initials. The name itself is never used instead.
    public static string? Of(string name, string email)
    {
        if (InName.IsMatch(name.Trim())) return name.Trim();
        var match = InEmail.Match(email.Trim());
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }
}
