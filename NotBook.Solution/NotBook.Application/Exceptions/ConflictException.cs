namespace NotBook.Application.Exceptions
{
    // The request clashes with existing state (e.g. an email already registered). Maps to 409.
    public class ConflictException : AppException
    {
        public ConflictException(string message, string code = "conflict") : base(message, code) { }
    }
}
