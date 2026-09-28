namespace NotBook.Application.Exceptions
{
    // A request that is well-formed but violates a business rule (e.g. break-duration
    // ratio, "already in another session", "session is full"). Maps to 400 over REST
    // and a HubException over SignalR.
    public class BusinessRuleException : AppException
    {
        public BusinessRuleException(string message, string code = "business_rule") : base(message, code) { }
    }
}
