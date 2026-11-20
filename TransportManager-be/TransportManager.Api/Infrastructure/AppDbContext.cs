using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;

namespace TransportManager.Api.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<Driver> Drivers => Set<Driver>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AuditEntry>(entry =>
        {
            entry.Property(auditEntry => auditEntry.ActorType).HasMaxLength(50);
            entry.Property(auditEntry => auditEntry.ActorUserId).HasMaxLength(450);
            entry.Property(auditEntry => auditEntry.ActorName).HasMaxLength(256);
            entry.Property(auditEntry => auditEntry.Operation).HasMaxLength(100);
            entry.Property(auditEntry => auditEntry.EntityType).HasMaxLength(100);
            entry.Property(auditEntry => auditEntry.EntityId).HasMaxLength(450);
            entry.Property(auditEntry => auditEntry.EntityKey).HasMaxLength(256);
            entry.HasIndex(auditEntry => new { auditEntry.EntityType, auditEntry.EntityId });
            entry.HasIndex(auditEntry => auditEntry.OccurredAtUtc);
        });

        // SQLite does not enforce the lengths; the API enforces the field limits.
        builder.Entity<Driver>(driver =>
        {
            driver.Property(entity => entity.FirstName).HasMaxLength(100);
            driver.Property(entity => entity.LastName).HasMaxLength(100);
            driver.Property(entity => entity.PhoneNumber).HasMaxLength(32);
            driver.Property(entity => entity.Note).HasMaxLength(1000);
            driver.Property(entity => entity.DeactivationReason).HasMaxLength(500);
            // Like AuditEntry.ActorUserId: a recorded identifier, not a relationship to the account.
            driver.Property(entity => entity.DeactivatedByUserId).HasMaxLength(450);
            driver.Property(entity => entity.DeactivatedByName).HasMaxLength(256);
            driver.Property(entity => entity.Version).IsConcurrencyToken();
        });
    }
}
