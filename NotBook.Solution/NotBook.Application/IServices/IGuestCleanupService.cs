namespace NotBook.Application.IServices
{
    public interface IGuestCleanupService
    {
        // Returns how many guest accounts were deleted.
        Task<int> CleanupAsync(CancellationToken ct);
    }
}
