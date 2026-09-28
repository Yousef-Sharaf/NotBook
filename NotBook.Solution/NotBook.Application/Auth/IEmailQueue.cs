namespace NotBook.Application.Auth
{
    public record EmailMessage(string To, string Subject, string HtmlBody, string TextBody);

    // Fire-and-forget: sending happens on a background worker, so an endpoint like
    // forgot-password returns in the same time whether or not the email exists (no
    // timing side channel) and a slow SMTP server never slows a request down.
    public interface IEmailQueue
    {
        void Enqueue(EmailMessage message);
    }

    // Builds the absolute links placed in emails, from the configured public app URL.
    public interface IAppLinkBuilder
    {
        string EmailConfirmation(Guid userId, string token);
        string PasswordReset(string email, string token);
    }

    // Lets the Application layer drop a user's cached SecurityStamp the moment it
    // rotates, so their old access tokens stop working immediately on this server.
    public interface ISecurityStampInvalidator
    {
        void Invalidate(Guid userId);
    }
}
