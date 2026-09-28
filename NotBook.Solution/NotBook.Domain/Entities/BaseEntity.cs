namespace NotBook.Domain.Entities
{
    public class BaseEntity
    {
        public Guid Id { get; set; }

        // Both are stamped by the Infrastructure SaveChanges interceptor (AuditInterceptor);
        // the initializers only matter for objects that never reach the database.
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
