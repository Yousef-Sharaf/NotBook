using System.Net;

namespace NotBook.Application.Auth
{
    public static class EmailTemplates
    {
        public static EmailMessage ConfirmEmail(string to, string displayName, string link) => Build(
            to,
            "Confirm your NotBook email",
            displayName,
            "Confirm your email address to start creating focus sessions.",
            "Confirm email",
            link,
            "This link expires in 24 hours. If you didn't create a NotBook account, you can ignore this email.");

        public static EmailMessage ResetPassword(string to, string displayName, string link) => Build(
            to,
            "Reset your NotBook password",
            displayName,
            "Someone (hopefully you) asked to reset your NotBook password.",
            "Reset password",
            link,
            "This link expires in 1 hour and can be used once. If you didn't ask for this, ignore this email — your password won't change.");

        private static EmailMessage Build(
            string to, string subject, string displayName, string intro, string cta, string link, string footer)
        {
            var name = WebUtility.HtmlEncode(displayName);
            var href = WebUtility.HtmlEncode(link);

            var html = $"""
                <!doctype html>
                <html><body style="margin:0;padding:24px;background:#f3f7f4;font-family:Segoe UI,Arial,sans-serif;color:#1a2e22">
                  <div style="max-width:480px;margin:0 auto;background:#fff;border-radius:12px;padding:32px">
                    <h1 style="margin:0 0 16px;font-size:20px;color:#1b6b3a">NotBook</h1>
                    <p>Hi {name},</p>
                    <p>{WebUtility.HtmlEncode(intro)}</p>
                    <p style="margin:24px 0">
                      <a href="{href}" style="background:#1b6b3a;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;display:inline-block">{WebUtility.HtmlEncode(cta)}</a>
                    </p>
                    <p style="font-size:13px;color:#5b6b61">Or paste this link into your browser:<br><span style="word-break:break-all">{href}</span></p>
                    <p style="font-size:13px;color:#5b6b61">{WebUtility.HtmlEncode(footer)}</p>
                  </div>
                </body></html>
                """;

            var text = $"Hi {displayName},\n\n{intro}\n\n{cta}: {link}\n\n{footer}\n";

            return new EmailMessage(to, subject, html, text);
        }
    }
}
