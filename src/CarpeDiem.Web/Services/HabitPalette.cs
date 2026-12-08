namespace CarpeDiem.Web.Services;

public static class HabitPalette
{
    /// <summary>Twenty colours in rainbow order; the first eight were the original palette.</summary>
    public static readonly string[] Colors =
    [
        "#e2673a", "#d4a017", "#3d9970", "#2a9d8f", "#4f7cac", "#7b61c4", "#c2477a", "#8a6f4d",
        "#e5484d", "#f76b15", "#f5b700", "#8db600", "#30a46c", "#12a594", "#0090ff", "#3e63dd",
        "#8e4ec6", "#d6409f", "#e93d82", "#6f6e77",
    ];

    /// <summary>The same colours, ordered by hue for the picker.</summary>
    public static readonly string[] PickerColors =
    [
        "#e5484d", "#e93d82", "#d6409f", "#c2477a", "#8e4ec6", "#7b61c4", "#3e63dd", "#4f7cac", "#0090ff", "#12a594",
        "#2a9d8f", "#30a46c", "#3d9970", "#8db600", "#f5b700", "#d4a017", "#f76b15", "#e2673a", "#8a6f4d", "#6f6e77",
    ];

    public static readonly string[] Icons =
    [
        "✨", "💪", "🏃", "🚴", "🏊", "🧘", "📚", "✍️", "🧠", "💻", "♟️", "🎸", "🎹", "🎨", "🗣️", "🎓",
        "💧", "🥗", "🍎", "☕", "💊", "😴", "🌅", "🧹", "🧺", "🌱", "🐕", "📵", "🚭", "💰", "📞", "🙏",
    ];

    private static readonly (string[] Keywords, string Icon)[] Guesses =
    [
        (["gym", "lift", "workout", "push", "pull", "squat", "abs", "train"], "i:dumbbell"),
        (["stretch", "yoga", "mobility"], "i:person-standing"),
        (["walk", "steps"], "i:footprints"),
        (["run", "jog", "cardio"], "i:activity"),
        (["bike", "cycle"], "i:bike"),
        (["swim"], "i:waves"),
        (["hike"], "i:mountain"),
        (["chess"], "i:chess-knight"),
        (["read", "book", "chapter", "page"], "i:book-open"),
        (["study", "class", "school", "homework", "exam"], "i:graduation-cap"),
        (["learn", "french", "spanish", "arabic", "language", "duolingo"], "i:languages"),
        (["meditat", "breath", "pray", "mindful"], "i:sparkles"),
        (["water", "hydrat", "drink"], "i:glass-water"),
        (["coffee"], "i:coffee"),
        (["eat", "vegg", "salad", "meal", "protein", "fruit"], "i:salad"),
        (["cook"], "i:utensils"),
        (["sleep", "bed"], "i:moon"),
        (["wake", "morning"], "i:sunrise"),
        (["write", "blog"], "i:pen-line"),
        (["journal", "diary"], "i:notebook-pen"),
        (["guitar"], "i:guitar"),
        (["piano"], "i:piano"),
        (["music", "sing", "practice"], "i:music"),
        (["draw", "paint", "art"], "i:palette"),
        (["clean", "tidy", "chore", "dishes"], "i:spray-can"),
        (["laundry"], "i:shirt"),
        (["vitamin", "pill", "medic", "supplement"], "i:pill"),
        (["skin", "floss", "teeth", "shower"], "i:shower-head"),
        (["plant", "garden"], "i:sprout"),
        (["dog", "walk the"], "i:dog"),
        (["phone", "screen", "social", "scroll", "tiktok", "instagram"], "i:phone-off"),
        (["smok", "vape"], "i:cigarette-off"),
        (["alcohol", "drink less", "beer"], "i:wine-off"),
        (["code", "leetcode", "program", "project", "github"], "i:code"),
        (["save", "budget", "invest"], "i:piggy-bank"),
        (["money", "spend"], "i:wallet"),
        (["call", "family", "mom", "dad"], "i:phone"),
        (["friend", "text"], "i:users"),
        (["grateful", "gratitude"], "i:smile"),
    ];

    public static string Next(int index) => Colors[index % Colors.Length];

    /// <summary>Picks a fitting line icon from the habit's name, e.g. "Gym" → a dumbbell.</summary>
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

        return "i:target";
    }
}
