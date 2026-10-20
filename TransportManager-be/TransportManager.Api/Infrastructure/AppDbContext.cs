using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;

namespace TransportManager.Api.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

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
    }
}
