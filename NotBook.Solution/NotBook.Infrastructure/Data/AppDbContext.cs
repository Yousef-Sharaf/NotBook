using Microsoft.EntityFrameworkCore;
using NotBook.Domain.Entities;

namespace NotBook.Infrastructure.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {}

        public DbSet<User> Users => Set<User>();
        public DbSet<Session> Sessions => Set<Session>();
        public DbSet<FocusRecord> FocusRecords => Set<FocusRecord>();
        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
        public DbSet<UserToken> UserTokens => Set<UserToken>();

        // Every timestamp in this app is UTC, but SQLite stores DateTime as text with no
        // zone, so values come back as DateTimeKind.Unspecified and serialize without a
        // "Z" — browsers would then read them as local time. Stamp them UTC on the way out.
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
            configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>(user =>
            {
                user.Property(u => u.Username).HasMaxLength(64).IsRequired();
                user.Property(u => u.Email).HasMaxLength(254);
                user.Property(u => u.NormalizedEmail).HasMaxLength(254);
                user.Property(u => u.PasswordHash).HasMaxLength(512);
                user.Property(u => u.GoogleSubject).HasMaxLength(255);
                user.Property(u => u.Role).HasMaxLength(20).IsRequired();
                user.Property(u => u.SecurityStamp).HasMaxLength(64).IsRequired();

                user.HasIndex(u => u.GoogleSubject).IsUnique().HasFilter("[GoogleSubject] IS NOT NULL");
                user.HasIndex(u => u.NormalizedEmail).IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
                // Guest cleanup: WHERE IsGuest AND COALESCE(LastSeenAtUtc, CreatedAt) < @cutoff
                user.HasIndex(u => new { u.IsGuest, u.LastSeenAtUtc });
                // Admin user list default sort.
                user.HasIndex(u => u.CreatedAt);
            });

            modelBuilder.Entity<Session>(session =>
            {
                session.Property(s => s.JoinCode).HasMaxLength(12).IsRequired();
                session.Property(s => s.Name).HasMaxLength(100);

                session.HasOne(s => s.CreatedByUser)
                    .WithMany(u => u.CreatedSessions)
                    .HasForeignKey(s => s.CreatedByUserId)
                    .OnDelete(DeleteBehavior.Restrict);

                session.HasIndex(s => s.JoinCode).IsUnique();
                // "My sessions" list: WHERE CreatedByUserId = @me ORDER BY CreatedAt DESC.
                // Also serves as the FK index.
                session.HasIndex(s => new { s.CreatedByUserId, s.CreatedAt });
            });

            // Cascade: deleting a user (guest cleanup) takes their focus history with
            // them. Restrict on Session: sessions are only ever soft-ended (EndedAtUtc).
            modelBuilder.Entity<FocusRecord>(record =>
            {
                record.HasOne(f => f.User)
                    .WithMany(u => u.FocusRecords)
                    .HasForeignKey(f => f.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                record.HasOne<Session>()
                    .WithMany()
                    .HasForeignKey(f => f.SessionId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Stats totals + history: WHERE UserId = @me [AND CompletedAtUtc BETWEEN ...]
                // ORDER BY CompletedAtUtc DESC. Also serves as the UserId FK index.
                record.HasIndex(f => new { f.UserId, f.CompletedAtUtc });
            });

            modelBuilder.Entity<RefreshToken>(token =>
            {
                token.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
                token.Property(t => t.RevokedReason).HasMaxLength(64);
                token.Property(t => t.CreatedByIp).HasMaxLength(64);
                token.Property(t => t.UserAgent).HasMaxLength(256);

                token.HasOne(t => t.User)
                    .WithMany(u => u.RefreshTokens)
                    .HasForeignKey(t => t.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                token.HasIndex(t => t.TokenHash).IsUnique();
                token.HasIndex(t => t.FamilyId);
                token.HasIndex(t => new { t.UserId, t.RevokedAtUtc });
                token.HasIndex(t => t.ExpiresAtUtc);
            });

            modelBuilder.Entity<UserToken>(token =>
            {
                token.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
                token.Property(t => t.Purpose).HasConversion<int>();

                token.HasOne(t => t.User)
                    .WithMany()
                    .HasForeignKey(t => t.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                token.HasIndex(t => new { t.UserId, t.Purpose });
            });
        }
    }
}
