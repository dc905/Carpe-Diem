namespace CarpeDiem.Web.Services;

public static class HabitPalette
{
    public static readonly string[] Colors =
        ["#e2673a", "#d4a017", "#3d9970", "#2a9d8f", "#4f7cac", "#7b61c4", "#c2477a", "#8a6f4d"];

    public static readonly string[] Icons =
        ["✨", "💪", "🏃", "📚", "🧘", "💧", "🥗", "😴", "✍️", "🎸", "🧹", "💊", "🌱", "📵", "🧠", "💰"];

    private static readonly (string[] Keywords, string Icon)[] Guesses =
    [
        (["gym", "lift", "workout", "push", "pull", "squat", "abs", "train"], "💪"),
        (["run", "jog", "walk", "steps", "cardio", "bike", "cycle"], "🏃"),
        (["read", "book", "study", "chapter", "learn"], "📚"),
        (["meditat", "breath", "yoga", "pray", "mindful"], "🧘"),
        (["water", "hydrat", "drink"], "💧"),
        (["eat", "vegg", "fruit", "salad", "cook", "meal", "protein"], "🥗"),
        (["sleep", "bed", "wake"], "😴"),
        (["write", "journal", "diary", "blog"], "✍️"),
        (["guitar", "piano", "music", "practice", "sing"], "🎸"),
        (["clean", "tidy", "laundry", "dishes", "chore"], "🧹"),
        (["vitamin", "pill", "medic", "supplement", "floss", "skin"], "💊"),
        (["plant", "garden"], "🌱"),
        (["phone", "screen", "social", "scroll"], "📵"),
        (["code", "leetcode", "program", "project"], "🧠"),
        (["save", "budget", "money", "invest", "spend"], "💰"),
        (["call", "text", "family", "friend", "mom", "dad"], "📞"),
    ];

    public static string Next(int index) => Colors[index % Colors.Length];

    /// <summary>Picks a fitting emoji from the habit's name, e.g. "Gym" → 💪.</summary>
    public static string GuessIcon(string name)
    {
        var lower = name.ToLowerInvariant();
        foreach (var (keywords, icon) in Guesses)
        {
            if (keywords.Any(lower.Contains))
            {
                return icon;
            }
        }

        return "✨";
    }
}
