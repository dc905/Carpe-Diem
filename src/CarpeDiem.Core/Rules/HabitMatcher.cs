using System.Globalization;
using System.Text;
using CarpeDiem.Core.Models;

namespace CarpeDiem.Core.Rules;

/// <summary>
/// Finds the habit someone means from spoken or typed words ("gym", "the reading one", "drink water"),
/// ignoring case, accents, emoji and small typos.
/// </summary>
public static class HabitMatcher
{
    private static readonly HashSet<string> Filler = ["the", "my", "a", "an", "one", "habit", "check", "in", "did", "done", "i", "for", "le", "la", "mon", "ma"];

    public static Habit? Find(IEnumerable<Habit> habits, string? spoken)
    {
        var query = Words(spoken);
        if (query.Count == 0)
        {
            return null;
        }

        var joined = string.Join(' ', query);
        Habit? best = null;
        var bestScore = 0.0;
        foreach (var habit in habits)
        {
            var name = Words(habit.Name);
            if (name.Count == 0)
            {
                continue;
            }

            var score = Score(query, joined, name);
            if (score > bestScore)
            {
                best = habit;
                bestScore = score;
            }
        }

        return bestScore >= 0.5 ? best : null;
    }

    private static double Score(IReadOnlyList<string> query, string joined, IReadOnlyList<string> name)
    {
        var full = string.Join(' ', name);
        if (full == joined)
        {
            return 10;
        }

        if (full.StartsWith(joined, StringComparison.Ordinal))
        {
            return 5;
        }

        // Share of the query's words that match a word of the name (exactly, by prefix, or with a small typo).
        var hits = query.Count(q => name.Any(n => n == q || (q.Length >= 3 && n.StartsWith(q, StringComparison.Ordinal)) || (n.Length >= 4 && q.StartsWith(n, StringComparison.Ordinal)) || Close(q, n)));
        return (double)hits / query.Count + (hits > 0 ? 0.1 * hits / name.Count : 0);
    }

    private static bool Close(string a, string b)
    {
        if (Math.Min(a.Length, b.Length) < 4 || Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        return Distance(a, b) <= 1;
    }

    private static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    private static List<string> Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var builder = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        var words = builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var meaningful = words.Where(w => !Filler.Contains(w)).ToList();
        return meaningful.Count > 0 ? meaningful : words;
    }
}
