using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;

namespace TransportManager.Api.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<Driver> Drivers => Set<Driver>();

    public DbSet<VehicleStatus> VehicleStatuses => Set<VehicleStatus>();

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();

    public DbSet<Client> Clients => Set<Client>();

    public DbSet<Country> Countries => Set<Country>();

    public DbSet<City> Cities => Set<City>();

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

        builder.Entity<VehicleStatus>(status =>
        {
            status.Property(entity => entity.Code).HasMaxLength(50);
            status.HasIndex(entity => entity.Code).IsUnique();
        });

        // SQLite does not enforce the lengths; the API enforces the field limits.
        builder.Entity<Vehicle>(vehicle =>
        {
            vehicle.Property(entity => entity.RegistrationPlate).HasMaxLength(15);
            // The stored plate is already uppercased with sr-Latn-RS rules, so removing the ASCII
            // space and hyphen is enough for Serbian letters too. Must match VehiclePlate.Key.
            vehicle.Property(entity => entity.RegistrationPlateKey)
                .HasMaxLength(15)
                .HasComputedColumnSql("replace(replace(\"RegistrationPlate\", ' ', ''), '-', '')", stored: false);
            // Catches two saves of one plate that race past the service's check.
            vehicle.HasIndex(entity => entity.RegistrationPlateKey).IsUnique();
            vehicle.Property(entity => entity.Make).HasMaxLength(50);
            vehicle.Property(entity => entity.Model).HasMaxLength(50);
            // At most 100 l/100 km with one decimal place.
            vehicle.Property(entity => entity.ConsumptionNorm).HasPrecision(4, 1);
            // A status that a vehicle uses cannot be deleted (docs/DESIGN.md, vehicle statuses).
            vehicle.HasOne(entity => entity.Status)
                .WithMany()
                .HasForeignKey(entity => entity.StatusId)
                .OnDelete(DeleteBehavior.Restrict);
            // A driver who is on a vehicle cannot be deleted; drivers are never deleted anyway.
            vehicle.HasOne(entity => entity.CurrentDriver)
                .WithOne(driver => driver.CurrentVehicle)
                .HasForeignKey<Vehicle>(entity => entity.CurrentDriverId)
                .OnDelete(DeleteBehavior.Restrict);
            // A driver is on at most one vehicle, also when two saves race. SQLite treats every
            // null as distinct, so any number of vehicles can be without a driver.
            vehicle.HasIndex(entity => entity.CurrentDriverId).IsUnique();
            vehicle.Property(entity => entity.DeactivationReason).HasMaxLength(500);
            // Like AuditEntry.ActorUserId: a recorded identifier, not a relationship to the account.
            vehicle.Property(entity => entity.DeactivatedByUserId).HasMaxLength(450);
            vehicle.Property(entity => entity.DeactivatedByName).HasMaxLength(256);
            vehicle.Property(entity => entity.Version).IsConcurrencyToken();
        });

        // SQLite does not enforce the lengths; the API enforces the field limits.
        builder.Entity<Client>(client =>
        {
            client.Property(entity => entity.Name).HasMaxLength(200);
            client.Property(entity => entity.NameKey).HasMaxLength(200);
            client.Property(entity => entity.TaxNumber).HasMaxLength(30);
            client.Property(entity => entity.TaxNumberKey).HasMaxLength(30);
            client.Property(entity => entity.City).HasMaxLength(100);
            // Catch two saves of one name or tax number that race past the service's check.
            client.HasIndex(entity => entity.NameKey).IsUnique();
            client.HasIndex(entity => entity.TaxNumberKey).IsUnique();
            client.Property(entity => entity.Version).IsConcurrencyToken();
        });

        builder.Entity<Country>(country =>
        {
            country.Property(entity => entity.Name).HasMaxLength(100);
            country.Property(entity => entity.Code).HasMaxLength(2);
            country.HasIndex(entity => entity.Code).IsUnique();
        });

        // SQLite does not enforce the lengths; the API enforces the field limits.
        builder.Entity<City>(city =>
        {
            city.Property(entity => entity.Name).HasMaxLength(100);
            city.Property(entity => entity.NameKey).HasMaxLength(100);
            city.Property(entity => entity.PostalCode).HasMaxLength(12);
            city.Property(entity => entity.PostalCodeKey).HasMaxLength(12);
            // A country that a city uses cannot be deleted.
            city.HasOne(entity => entity.Country)
                .WithMany()
                .HasForeignKey(entity => entity.CountryId)
                .OnDelete(DeleteBehavior.Restrict);
            // Only a city that repeats all three is refused. Catches two saves of one city that race
            // past the service's check.
            city.HasIndex(entity => new { entity.CountryId, entity.PostalCodeKey, entity.NameKey }).IsUnique();
            city.Property(entity => entity.Version).IsConcurrencyToken();
        });
    }
}
