using System.Text.RegularExpressions;

namespace ExamPlannerServer.Export;

// The last check before a file is handed out: does any text in it identify a person the system knows?
// The export never reads student data into a cell, so this should never find anything. It is here for data that
// was imported or typed into the wrong field, for example a student id in the name of a class.
public sealed class IdentityGuard
{
    private static readonly Regex Email = new(@"[^\s@]+@[^\s@]+\.[^\s@]+", RegexOptions.Compiled);
    private static readonly Regex Word = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

    // Names and ids, cut into words. Compared word by word, so "ANN" is not found in "PLANNING".
    // Grouped by their first word, which keeps the check fast with thousands of students.
    private readonly ILookup<string, string[]> _identities;

    public IdentityGuard(IEnumerable<string> names, IEnumerable<int> studentNumbers)
    {
        _identities = names
            // Shorter than three characters is not enough to tell a name from a programme prefix such as "IT".
            .Where(name => name.Trim().Length >= 3)
            // A short number says nothing by itself ("12" is also a date), a VIA id has six digits.
            .Concat(studentNumbers.Where(n => n >= 10000).Select(n => n.ToString()))
            .Select(Words)
            .Where(words => words.Length > 0)
            .ToLookup(words => words[0]);
    }

    public bool Identifies(string text)
    {
        if (Email.IsMatch(text)) return true;

        var words = Words(text);
        for (var start = 0; start < words.Length; start++)
            foreach (var identity in _identities[words[start]])
                if (words.AsSpan(start).StartsWith(identity))
                    return true;

        return false;
    }

    private static string[] Words(string text) =>
        Word.Matches(text).Select(m => m.Value.ToUpperInvariant()).ToArray();
}
