namespace CarpeDiem.Core.Rules;

/// <summary>Share links look like <c>https://site/share/{token}</c>.</summary>
public static class ShareLink
{
    /// <summary>"https://site/share/abc123" or "abc123" → "abc123"; anything else → null.</summary>
    public static string? TokenFrom(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var value = input.Trim();
        var marker = value.LastIndexOf("/share/", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            value = value[(marker + "/share/".Length)..];
        }

        value = value.Split('?', '#', '/')[0];
        return value.Length is >= 8 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? value : null;
    }
}
