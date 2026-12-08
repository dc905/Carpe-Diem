namespace CarpeDiem.Web.Services;

/// <summary>
/// Line icons for habits, from Lucide (ISC licence, see THIRD-PARTY-NOTICES.md). A habit's <c>Icon</c> is either
/// an emoji or <c>i:name</c> for one of these. Each has an emoji for places that can only show text (Siri, the extension).
/// </summary>
public static class HabitIcons
{
    public const string Prefix = "i:";

    public sealed record Glyph(string Key, string Label, string Emoji, string Svg);

    public static readonly Glyph[] All =
    [
        new("dumbbell", "Gym", "💪", "<path d='M17.596 12.768a2 2 0 1 0 2.829-2.829l-1.768-1.767a2 2 0 0 0 2.828-2.829l-2.828-2.828a2 2 0 0 0-2.829 2.828l-1.767-1.768a2 2 0 1 0-2.829 2.829z' /> <path d='m2.5 21.5 1.4-1.4' /> <path d='m20.1 3.9 1.4-1.4' /> <path d='M5.343 21.485a2 2 0 1 0 2.829-2.828l1.767 1.768a2 2 0 1 0 2.829-2.829l-6.364-6.364a2 2 0 1 0-2.829 2.829l1.768 1.767a2 2 0 0 0-2.828 2.829z' /> <path d='m9.6 14.4 4.8-4.8' />"),
        new("person-standing", "Stretch", "🤸", "<path d='M12 8v6' /> <path d='m16 21-.59-1.27A32.6 32.6 0 0 0 12 14a32.6 32.6 0 0 0-3.41 5.73L8 21' /> <path d='M5 6s3.5 2 7 2 7-2 7-2' /> <circle cx='12' cy='4' r='1' fill='currentColor' />"),
        new("footprints", "Walk", "🚶", "<path d='M4 16v-2.38C4 11.5 2.97 10.5 3 8c.03-2.72 1.49-6 4.5-6C9.37 2 10 3.8 10 5.5c0 3.11-2 5.66-2 8.68V16a2 2 0 1 1-4 0' /> <path d='M20 20v-2.38c0-2.12 1.03-3.12 1-5.62-.03-2.72-1.49-6-4.5-6C14.63 6 14 7.8 14 9.5c0 3.11 2 5.66 2 8.68V20a2 2 0 1 0 4 0' /> <path d='M16 17h4' /> <path d='M4 13h4' />"),
        new("bike", "Bike", "🚴", "<path d='M12 17.5v-2.672a2 2 0 0 0-.586-1.414l-2.006-2.006a.5.5 0 0 1 .053-.754l3.116-2.337a.5.5 0 0 1 .716.123l1.113 1.67a2 2 0 0 0 1.664.89H17' /> <circle cx='16' cy='5' r='1' fill='currentColor' /> <circle cx='18.5' cy='17.5' r='3.5' /> <circle cx='5.5' cy='17.5' r='3.5' />"),
        new("activity", "Cardio", "🏃", "<path d='M22 12h-2.48a2 2 0 0 0-1.93 1.46l-2.35 8.36a.25.25 0 0 1-.48 0L9.24 2.18a.25.25 0 0 0-.48 0l-2.35 8.36A2 2 0 0 1 4.49 12H2' />"),
        new("mountain", "Hike", "⛰️", "<path d='m8 3 4 8 5-5 5 15H2z' />"),
        new("waves", "Swim", "🏊", "<path d='M2 12q2.5 2 5 0t5 0 5 0 5 0' /> <path d='M2 19q2.5 2 5 0t5 0 5 0 5 0' /> <path d='M2 5q2.5 2 5 0t5 0 5 0 5 0' />"),
        new("trophy", "Sport", "🏆", "<path d='M10 14.66V17a1 1 0 0 1-1 1 2 2 0 0 0-2 2v2' /> <path d='M14 14.66V17a1 1 0 0 0 1 1 2 2 0 0 1 2 2v2' /> <path d='M17.916 10H19.5A2.5 2.5 0 0 0 22 7.5V5a1 1 0 0 0-1-1h-3' /> <path d='M4 22h16' /> <path d='M6 9a6 6 0 0 0 12 0V3a1 1 0 0 0-1-1H7a1 1 0 0 0-1 1z' /> <path d='M6.084 10H4.5A2.5 2.5 0 0 1 2 7.5V5a1 1 0 0 1 1-1h3' />"),
        new("book-open", "Read", "📚", "<path d='M12 5v16' /> <path d='M20.001 19A2 2 0 0 0 22 17V5a2 2 0 0 0-1.999-2L16 3.002A5 5 0 0 0 12 5a5 5 0 0 0-4-2H4a2 2 0 0 0-2 2v12a2 2 0 0 0 1.999 2H8a5 5 0 0 1 4 2 5 5 0 0 1 4-2z' />"),
        new("graduation-cap", "Study", "🎓", "<path d='M21.42 10.922a1 1 0 0 0-.019-1.838L12.83 5.18a2 2 0 0 0-1.66 0L2.6 9.08a1 1 0 0 0 0 1.832l8.57 3.908a2 2 0 0 0 1.66 0z' /> <path d='M22 10v6' /> <path d='M6 12.5V16a6 3 0 0 0 12 0v-3.5' />"),
        new("languages", "Language", "🗣️", "<path d='m5 8 6 6' /> <path d='m4 14 6-6 2-3' /> <path d='M2 5h12' /> <path d='M7 2h1' /> <path d='m22 22-5-10-5 10' /> <path d='M14 18h6' />"),
        new("brain", "Learn", "🧠", "<path d='M12 18V5' /> <path d='M15 13a4.17 4.17 0 0 1-3-4 4.17 4.17 0 0 1-3 4' /> <path d='M17.707 6.294A3 3 0 1 0 12 5a3 3 0 1 0-5.707 1.294' /> <path d='M17.996 5.125a4 4 0 0 1 2.526 5.77' /> <path d='M18 18a4 4 0 0 0 2-7.465' /> <path d='M19.967 17.482a4 4 0 1 1-7.967.517 4 4 0 1 1-7.967-.517' /> <path d='M6 18a4 4 0 0 1-2-7.465' /> <path d='M6.004 5.125a4 4 0 0 0-2.526 5.77' />"),
        new("code", "Code", "💻", "<path d='m16 18 6-6-6-6' /> <path d='m8 6-6 6 6 6' />"),
        new("laptop", "Work", "💼", "<path d='M18 5a2 2 0 0 1 2 2v8.526a2 2 0 0 0 .212.897l1.068 2.127a1 1 0 0 1-.9 1.45H3.62a1 1 0 0 1-.9-1.45l1.068-2.127A2 2 0 0 0 4 15.526V7a2 2 0 0 1 2-2z' /> <path d='M20.054 15.987H3.946' />"),
        new("briefcase", "Job", "💼", "<path d='M16 20V4a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16' /> <rect width='20' height='14' x='2' y='6' rx='2' />"),
        new("chess-knight", "Chess", "♟️", "<path d='M5 20a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v1a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1z' /> <path d='M16.5 18c1-2 2.5-5 2.5-9a7 7 0 0 0-7-7H6.635a1 1 0 0 0-.768 1.64L7 5l-2.32 5.802a2 2 0 0 0 .95 2.526l2.87 1.456' /> <path d='m15 5 1.425-1.425' /> <path d='m17 8 1.53-1.53' /> <path d='M9.713 12.185 7 18' />"),
        new("glass-water", "Water", "💧", "<path d='M5.116 4.104A1 1 0 0 1 6.11 3h11.78a1 1 0 0 1 .994 1.105L17.19 20.21A2 2 0 0 1 15.2 22H8.8a2 2 0 0 1-2-1.79z' /> <path d='M6 12a5 5 0 0 1 6 0 5 5 0 0 0 6 0' />"),
        new("droplet", "Drop", "💧", "<path d='M12 22a7 7 0 0 0 7-7c0-2-1-3.9-3-5.5s-3.5-4-4-6.5c-.5 2.5-2 4.9-4 6.5S5 13 5 15a7 7 0 0 0 7 7' />"),
        new("coffee", "Coffee", "☕", "<path d='M10 2v2' /> <path d='M14 2v2' /> <path d='M16 8a1 1 0 0 1 1 1v8a4 4 0 0 1-4 4H7a4 4 0 0 1-4-4V9a1 1 0 0 1 1-1h14a4 4 0 1 1 0 8h-1' /> <path d='M6 2v2' />"),
        new("apple", "Fruit", "🍎", "<path d='M12 6.528V3a1 1 0 0 1 1-1' /> <path d='M18.237 21A15 15 0 0 0 22 11a6 6 0 0 0-10-4.472A6 6 0 0 0 2 11a15.1 15.1 0 0 0 3.763 10 3 3 0 0 0 3.648.648 5.5 5.5 0 0 1 5.178 0A3 3 0 0 0 18.237 21' />"),
        new("salad", "Salad", "🥗", "<path d='M19.496 12a2.5 2.5 0 0 0 .399-2.214A2 2 0 0 0 20.32 6.5 2 2 0 0 0 19 3a2 2 0 0 0-1.5.68 2 2 0 0 0-3.287.424 2.5 2.5 0 0 0-3.189 2.06A3 3 0 0 0 12 12l4-4' /> <path d='M4 12a1 1 0 0 0-.99 1.133A9 9 0 0 0 12 21a9 9 0 0 0 8.99-7.867A1 1 0 0 0 20 12z' /> <path d='M7 21h10' /> <path d='M9.85 6.907A3.5 3.5 0 0 0 5.05 12' />"),
        new("carrot", "Veggies", "🥕", "<path d='M15 16a1 1 0 0 0-7-7q-4 4-5.987 12.385a.5.5 0 0 0 .602.602Q11 20 15 16l-3-3' /> <path d='M15 9q4 4 7 0-3-4-7 0 4-4 0-7-4 3 0 7' /> <path d='m8 15-2.58-2.58' />"),
        new("utensils", "Cook", "🍳", "<path d='M3 2v7c0 1.1.9 2 2 2h4a2 2 0 0 0 2-2V2' /> <path d='M7 2v20' /> <path d='M21 15V2a5 5 0 0 0-5 5v6c0 1.1.9 2 2 2zm0 0v7' />"),
        new("pill", "Vitamins", "💊", "<path d='m10.5 20.5 10-10a4.95 4.95 0 1 0-7-7l-10 10a4.95 4.95 0 1 0 7 7' /> <path d='m8.5 8.5 7 7' />"),
        new("heart-pulse", "Health", "❤️", "<path d='M2 9.5a5.5 5.5 0 0 1 9.591-3.676.56.56 0 0 0 .818 0A5.49 5.49 0 0 1 22 9.5c0 2.29-1.5 4-3 5.5l-5.492 5.313a2 2 0 0 1-3 .019L5 15c-1.5-1.5-3-3.2-3-5.5' /> <path d='M3.22 13H9.5l.5-1 2 4.5 2-7 1.5 3.5h5.27' />"),
        new("moon", "Sleep", "😴", "<path d='M20.985 12.486a9 9 0 1 1-9.473-9.472c.405-.022.617.46.402.803a6 6 0 0 0 8.268 8.268c.344-.215.825-.004.803.401' />"),
        new("bed", "Bed", "🛏️", "<path d='M2 4v16' /> <path d='M2 8h18a2 2 0 0 1 2 2v10' /> <path d='M2 17h20' /> <path d='M6 8v9' />"),
        new("sunrise", "Wake up", "🌅", "<path d='M12 3v6' /> <path d='M16 17a4 4 0 0 0-8 0' /> <path d='m19.07 9.93-1.41 1.41' /> <path d='M2 17h2' /> <path d='M20 17h2' /> <path d='M22 21H2' /> <path d='m4.93 9.93 1.41 1.41' /> <path d='m9 6 3-3 3 3' />"),
        new("sun", "Outside", "☀️", "<circle cx='12' cy='12' r='4' /> <path d='M12 2v2' /> <path d='M12 20v2' /> <path d='m4.93 4.93 1.41 1.41' /> <path d='m17.66 17.66 1.41 1.41' /> <path d='M2 12h2' /> <path d='M20 12h2' /> <path d='m6.34 17.66-1.41 1.41' /> <path d='m19.07 4.93-1.41 1.41' />"),
        new("alarm-clock", "Alarm", "⏰", "<circle cx='12' cy='13' r='8' /> <path d='M12 9v4l2 2' /> <path d='M5 3 2 6' /> <path d='m22 6-3-3' /> <path d='M6.38 18.7 4 21' /> <path d='M17.64 18.67 20 21' />"),
        new("timer", "Timer", "⏱️", "<line x1='10' x2='14' y1='2' y2='2' /> <line x1='12' x2='15' y1='14' y2='11' /> <circle cx='12' cy='14' r='8' />"),
        new("target", "Goal", "🎯", "<circle cx='12' cy='12' r='10' /> <circle cx='12' cy='12' r='6' /> <circle cx='12' cy='12' r='2' />"),
        new("pen-line", "Write", "✍️", "<path d='M13 21h8' /> <path d='M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497z' />"),
        new("notebook-pen", "Journal", "📓", "<path d='M13.4 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-7.4' /> <path d='M2 6h4' /> <path d='M2 10h4' /> <path d='M2 14h4' /> <path d='M2 18h4' /> <path d='M21.378 5.626a1 1 0 1 0-3.004-3.004l-5.01 5.012a2 2 0 0 0-.506.854l-.837 2.87a.5.5 0 0 0 .62.62l2.87-.837a2 2 0 0 0 .854-.506z' />"),
        new("guitar", "Guitar", "🎸", "<path d='m11.9 12.1 4.514-4.514' /> <path d='M20.1 2.3a1 1 0 0 0-1.4 0l-1.114 1.114A2 2 0 0 0 17 4.828v1.344a2 2 0 0 1-.586 1.414A2 2 0 0 1 17.828 7h1.344a2 2 0 0 0 1.414-.586L21.7 5.3a1 1 0 0 0 0-1.4z' /> <path d='m6 16 2 2' /> <path d='M8.23 9.85A3 3 0 0 1 11 8a5 5 0 0 1 5 5 3 3 0 0 1-1.85 2.77l-.92.38A2 2 0 0 0 12 18a4 4 0 0 1-4 4 6 6 0 0 1-6-6 4 4 0 0 1 4-4 2 2 0 0 0 1.85-1.23z' />"),
        new("piano", "Piano", "🎹", "<path d='M10 13v4' /> <path d='M14 13v4' /> <path d='M18 13v4' /> <path d='M2 13h20' /> <path d='M22 11.5A3.5 3.5 0 0 0 18.5 8a3.52 3.52 0 0 1-3.173-2A7 7 0 0 0 2 9v10a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2z' /> <path d='M6 13v4' />"),
        new("music", "Music", "🎵", "<path d='M21 16V3a1 1 0 0 0-1.28-.96l-10 2.917a1 1 0 0 0-.72.96V19' /> <circle cx='18' cy='16' r='3' /> <circle cx='6' cy='19' r='3' />"),
        new("palette", "Art", "🎨", "<path d='M12 22a1 1 0 0 1 0-20 10 9 0 0 1 10 9 5 5 0 0 1-5 5h-2.25a1.75 1.75 0 0 0-1.4 2.8l.3.4a1.75 1.75 0 0 1-1.4 2.8z' /> <circle cx='13.5' cy='6.5' r='.5' fill='currentColor' /> <circle cx='17.5' cy='10.5' r='.5' fill='currentColor' /> <circle cx='6.5' cy='12.5' r='.5' fill='currentColor' /> <circle cx='8.5' cy='7.5' r='.5' fill='currentColor' />"),
        new("camera", "Photo", "📷", "<path d='M13.997 4a2 2 0 0 1 1.76 1.05l.486.9A2 2 0 0 0 18.003 7H20a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2h1.997a2 2 0 0 0 1.759-1.048l.489-.904A2 2 0 0 1 10.004 4z' /> <circle cx='12' cy='13' r='3' />"),
        new("mic", "Speak", "🎤", "<path d='M12 19v3' /> <path d='M19 10v2a7 7 0 0 1-14 0v-2' /> <rect x='9' y='2' width='6' height='13' rx='3' />"),
        new("sparkles", "Skin", "✨", "<path d='M11.017 2.814a1 1 0 0 1 1.966 0l1.051 5.558a2 2 0 0 0 1.594 1.594l5.558 1.051a1 1 0 0 1 0 1.966l-5.558 1.051a2 2 0 0 0-1.594 1.594l-1.051 5.558a1 1 0 0 1-1.966 0l-1.051-5.558a2 2 0 0 0-1.594-1.594l-5.558-1.051a1 1 0 0 1 0-1.966l5.558-1.051a2 2 0 0 0 1.594-1.594z' /> <path d='M20 2v4' /> <path d='M22 4h-4' /> <circle cx='4' cy='20' r='2' />"),
        new("shower-head", "Shower", "🚿", "<path d='m4 4 2.5 2.5' /> <path d='M13.5 6.5a4.95 4.95 0 0 0-7 7' /> <path d='M15 5 5 15' /> <path d='M14 17v.01' /> <path d='M10 16v.01' /> <path d='M13 13v.01' /> <path d='M16 10v.01' /> <path d='M11 20v.01' /> <path d='M17 14v.01' /> <path d='M20 11v.01' />"),
        new("scissors", "Groom", "✂️", "<circle cx='6' cy='6' r='3' /> <path d='M8.12 8.12 12 12' /> <path d='M20 4 8.12 15.88' /> <circle cx='6' cy='18' r='3' /> <path d='M14.8 14.8 20 20' />"),
        new("shirt", "Laundry", "👕", "<path d='M20.38 3.46 16 2a4 4 0 0 1-8 0L3.62 3.46a2 2 0 0 0-1.34 2.23l.58 3.47a1 1 0 0 0 .99.84H6v10c0 1.1.9 2 2 2h8a2 2 0 0 0 2-2V10h2.15a1 1 0 0 0 .99-.84l.58-3.47a2 2 0 0 0-1.34-2.23' />"),
        new("spray-can", "Clean", "🧽", "<path d='m12 19 8-3' /> <path d='M14 6h-2' /> <path d='M18 8.172V5a1 1 0 0 0-1-1h-2a1 1 0 0 0-1 1v3.172' /> <path d='m20 11-8 3' /> <path d='M20 20a2 2 0 0 1-2 2h-4a2 2 0 0 1-2-2v-9a3 3 0 0 1 3-3h2a3 3 0 0 1 3 3z' /> <path d='M4 10h.01' /> <path d='M4 2h.01' /> <path d='M4 6h.01' /> <path d='M8 4h.01' /> <path d='M8 8h.01' />"),
        new("house", "Home", "🏠", "<path d='M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8' /> <path d='M3 10a2 2 0 0 1 .709-1.528l7-6a2 2 0 0 1 2.582 0l7 6A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z' />"),
        new("sprout", "Plants", "🌱", "<path d='M14 9.536V7a4 4 0 0 1 4-4h1.5a.5.5 0 0 1 .5.5V5a4 4 0 0 1-4 4 4 4 0 0 0-4 4c0 2 1 3 1 5a5 5 0 0 1-1 3' /> <path d='M4 9a5 5 0 0 1 8 4 5 5 0 0 1-8-4' /> <path d='M5 21h14' />"),
        new("dog", "Dog", "🐕", "<path d='M11.25 16.25h1.5L12 17z' /> <path d='M16 14v.5' /> <path d='M4.42 11.247A13.2 13.2 0 0 0 4 14.556C4 18.728 7.582 21 12 21s8-2.272 8-6.444a11.7 11.7 0 0 0-.493-3.309' /> <path d='M8 14v.5' /> <path d='M8.5 8.5c-.384 1.05-1.083 2.028-2.344 2.5-1.931.722-3.576-.297-3.656-1-.113-.994 1.177-6.53 4-7 1.923-.321 3.651.845 3.651 2.235A7.5 7.5 0 0 1 14 5.277c0-1.39 1.844-2.598 3.767-2.277 2.823.47 4.113 6.006 4 7-.08.703-1.725 1.722-3.656 1-1.261-.472-1.855-1.45-2.239-2.5' />"),
        new("wallet", "Spending", "💰", "<path d='M19 7V4a1 1 0 0 0-1-1H5a2 2 0 0 0 0 4h15a1 1 0 0 1 1 1v4h-3a2 2 0 0 0 0 4h3a1 1 0 0 0 1-1v-2a1 1 0 0 0-1-1' /> <path d='M3 5v14a2 2 0 0 0 2 2h15a1 1 0 0 0 1-1v-4' />"),
        new("piggy-bank", "Save", "🐷", "<path d='M11 17h3v2a1 1 0 0 0 1 1h2a1 1 0 0 0 1-1v-3a3.16 3.16 0 0 0 2-2h1a1 1 0 0 0 1-1v-2a1 1 0 0 0-1-1h-1a5 5 0 0 0-2-4V3a4 4 0 0 0-3.2 1.6l-.3.4H11a6 6 0 0 0-6 6v1a5 5 0 0 0 2 4v3a1 1 0 0 0 1 1h2a1 1 0 0 0 1-1z' /> <path d='M16 10h.01' /> <path d='M2 8v1a2 2 0 0 0 2 2h1' />"),
        new("phone", "Call", "📞", "<path d='M13.832 16.568a1 1 0 0 0 1.213-.303l.355-.465A2 2 0 0 1 17 15h3a2 2 0 0 1 2 2v3a2 2 0 0 1-2 2A18 18 0 0 1 2 4a2 2 0 0 1 2-2h3a2 2 0 0 1 2 2v3a2 2 0 0 1-.8 1.6l-.468.351a1 1 0 0 0-.292 1.233 14 14 0 0 0 6.392 6.384' />"),
        new("users", "Friends", "👥", "<path d='M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2' /> <path d='M16 3.128a4 4 0 0 1 0 7.744' /> <path d='M22 21v-2a4 4 0 0 0-3-3.87' /> <circle cx='9' cy='7' r='4' />"),
        new("hand-heart", "Kindness", "🤲", "<path d='M11 14h2a2 2 0 0 0 0-4h-3c-.6 0-1.1.2-1.4.6L3 16' /> <path d='m14.45 13.39 5.05-4.694C20.196 8 21 6.85 21 5.75a2.75 2.75 0 0 0-4.797-1.837.276.276 0 0 1-.406 0A2.75 2.75 0 0 0 11 5.75c0 1.2.802 2.248 1.5 2.946L16 11.95' /> <path d='m2 15 6 6' /> <path d='m7 20 1.6-1.4c.3-.4.8-.6 1.4-.6h4c1.1 0 2.1-.4 2.8-1.2l4.6-4.4a1 1 0 0 0-2.75-2.91' />"),
        new("smile", "Gratitude", "😊", "<path d='M15 10V9' /> <path d='M16.472 15a6 6 0 0 1-8.943 0' /> <path d='M9 10V9' /> <circle cx='12' cy='12' r='10' />"),
        new("phone-off", "No phone", "📵", "<path d='M10.1 13.9a14 14 0 0 0 3.732 2.668 1 1 0 0 0 1.213-.303l.355-.465A2 2 0 0 1 17 15h3a2 2 0 0 1 2 2v3a2 2 0 0 1-2 2 18 18 0 0 1-12.728-5.272' /> <path d='M22 2 2 22' /> <path d='M4.76 13.582A18 18 0 0 1 2 4a2 2 0 0 1 2-2h3a2 2 0 0 1 2 2v3a2 2 0 0 1-.8 1.6l-.468.351a1 1 0 0 0-.292 1.233 14 14 0 0 0 .244.473' />"),
        new("monitor-off", "No screens", "📵", "<path d='M12 17v4' /> <path d='M17 17H4a2 2 0 0 1-2-2V5a2 2 0 0 1 1.184-1.826' /> <path d='m2 2 20 20' /> <path d='M8 21h8' /> <path d='M8.656 3H20a2 2 0 0 1 2 2v10a2 2 0 0 1-.293 1.042' />"),
        new("cigarette-off", "No smoking", "🚭", "<path d='M12 12H3a1 1 0 0 0-1 1v2a1 1 0 0 0 1 1h13' /> <path d='M18 8c0-2.5-2-2.5-2-5' /> <path d='m2 2 20 20' /> <path d='M21 12a1 1 0 0 1 1 1v2a1 1 0 0 1-.5.866' /> <path d='M22 8c0-2.5-2-2.5-2-5' /> <path d='M7 12v4' />"),
        new("wine-off", "No alcohol", "🚱", "<path d='M8 22h8' /> <path d='M7 10h3m7 0h-1.343' /> <path d='M12 15v7' /> <path d='M7.307 7.307A12.3 12.3 0 0 0 7 10a5 5 0 0 0 7.391 4.391M8.638 2.981Q8.807 2.511 9 2h6c1.5 4 2 6 2 8q-.001.613-.145 1.198' /> <line x1='2' x2='22' y1='2' y2='22' />"),
        new("ban", "Quit", "🚫", "<circle cx='12' cy='12' r='10' /> <path d='M4.929 4.929 19.07 19.071' />"),
        new("flame", "Streak", "🔥", "<path d='M12 3q1 4 4 6.5t3 5.5a1 1 0 0 1-14 0 5 5 0 0 1 1-3 1 1 0 0 0 5 0c0-2-1.5-3-1.5-5q0-2 2.5-4' />"),
    ];

    private static readonly Dictionary<string, Glyph> ByKey = All.ToDictionary(g => g.Key);

    public static Glyph? Find(string? icon) =>
        icon is not null && icon.StartsWith(Prefix, StringComparison.Ordinal) ? ByKey.GetValueOrDefault(icon[Prefix.Length..]) : null;

    /// <summary>The habit's icon as text: the emoji itself, or the line icon's emoji.</summary>
    public static string AsText(string? icon) => Find(icon)?.Emoji ?? (string.IsNullOrWhiteSpace(icon) || icon.StartsWith(Prefix, StringComparison.Ordinal) ? "✨" : icon);
}
