using System.Net;

namespace CarpeDiem.Web.Services;

public static class EmailTemplates
{
    public static string PasswordReset(string? displayName, string link)
    {
        var name = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(displayName) ? "there" : displayName);
        var href = WebUtility.HtmlEncode(link);
        return $"""
            <div style="font-family:-apple-system,Segoe UI,Roboto,Arial,sans-serif;max-width:480px;margin:0 auto;padding:32px 24px;color:#121212">
              <p style="font-size:20px;font-weight:700;margin:0 0 16px">Hi {name},</p>
              <p style="font-size:16px;line-height:1.5;margin:0 0 24px">Someone asked to reset the password for your Carpe Diem account. If it was you, choose a new one below. The link works for 2 hours.</p>
              <a href="{href}" style="display:inline-block;background:#121212;color:#fff;text-decoration:none;font-weight:600;padding:14px 24px;border-radius:999px">Choose a new password</a>
              <p style="font-size:13px;color:#767676;line-height:1.5;margin:28px 0 0">If you didn't ask for this, you can ignore this email. Your password won't change.</p>
            </div>
            """;
    }
}
