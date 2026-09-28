namespace NotBook.Application.Exceptions
{
    // Base for every exception the API maps to a client-facing error. `Code` is a stable,
    // machine-readable identifier (e.g. "locked_out", "email_taken") that clients can
    // branch on without parsing the human-readable message.
    public abstract class AppException : Exception
    {
        protected AppException(string message, string code) : base(message)
        {
            Code = code;
        }

        public string Code { get; }
    }
}
