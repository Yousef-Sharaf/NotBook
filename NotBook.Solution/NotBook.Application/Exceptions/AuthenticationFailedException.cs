namespace NotBook.Application.Exceptions
{
    // Credentials didn't check out: wrong password, an invalid/expired Google or refresh
    // token, a locked account, or a valid JWT whose user no longer exists. Maps to 401.
    public class AuthenticationFailedException : AppException
    {
        public AuthenticationFailedException(string message, string code = "authentication_failed") : base(message, code) { }
    }
}
