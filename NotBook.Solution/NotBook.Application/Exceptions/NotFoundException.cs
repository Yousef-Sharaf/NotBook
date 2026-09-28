namespace NotBook.Application.Exceptions
{
    // A lookup by id/code found nothing. Maps to 404.
    public class NotFoundException : AppException
    {
        public NotFoundException(string message, string code = "not_found") : base(message, code) { }
    }
}
