namespace NotBook.Application.Exceptions
{
    // The caller is authenticated but not allowed to do this (e.g. a non-host trying
    // to control the timer, a guest trying to create a session). Maps to 403.
    public class ForbiddenException : AppException
    {
        public ForbiddenException(string message, string code = "forbidden") : base(message, code) { }
    }
}
