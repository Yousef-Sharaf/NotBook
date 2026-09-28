namespace NotBook.Infrastructure.Email
{
    // Any SMTP provider works (Brevo, Resend, Mailgun, SES, Gmail app passwords...).
    // With Host empty, emails are written to the log instead of sent — the default for
    // local development, so confirmation/reset links can be copied from the console.
    public class EmailOptions
    {
        public string? Host { get; set; }
        public int Port { get; set; } = 587;
        public string? Username { get; set; }
        public string? Password { get; set; }
        public bool UseStartTls { get; set; } = true;
        public string FromAddress { get; set; } = "no-reply@notbook.local";
        public string FromName { get; set; } = "NotBook";

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
    }

    public class AppOptions
    {
        // Where the Angular app is served; used to build links in emails.
        public string PublicUrl { get; set; } = "http://localhost:4200";
    }
}
