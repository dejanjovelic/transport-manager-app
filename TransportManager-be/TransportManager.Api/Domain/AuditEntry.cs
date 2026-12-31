namespace TransportManager.Api.Domain;

/// <summary>
/// An append-only audit record: who performed which operation on which record, when,
/// and the previous and new values of the relevant changed fields. Never contains a
/// password, password hash, security stamp, or token.
/// </summary>
public sealed class AuditEntry
{
    public long Id { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public required string ActorType { get; set; }

    public string? ActorUserId { get; set; }

    public string? ActorName { get; set; }

    public required string Operation { get; set; }

    public required string EntityType { get; set; }

    public required string EntityId { get; set; }

    public string? EntityKey { get; set; }

    public required string Changes { get; set; }
}

public static class AuditActorTypes
{
    public const string LocalSystemOperation = "LocalSystemOperation";

    /// <summary>A user signed in to the web application, recorded in ActorUserId and ActorName.</summary>
    public const string SignedInUser = "SignedInUser";
}

public static class AuditOperations
{
    public const string AdministratorRecovery = "AdministratorRecovery";

    public const string UserCreated = "UserCreated";

    public const string UserProfileUpdated = "UserProfileUpdated";

    public const string UserRoleChanged = "UserRoleChanged";

    public const string UserDeactivated = "UserDeactivated";

    public const string UserReactivated = "UserReactivated";

    public const string UserPasswordReset = "UserPasswordReset";

    public const string UserUnlocked = "UserUnlocked";

    public const string DriverCreated = "DriverCreated";

    public const string DriverUpdated = "DriverUpdated";

    public const string DriverDeactivated = "DriverDeactivated";

    public const string DriverReactivated = "DriverReactivated";

    public const string VehicleCreated = "VehicleCreated";

    public const string VehicleUpdated = "VehicleUpdated";

    public const string VehicleStatusChanged = "VehicleStatusChanged";

    public const string VehicleDriverChanged = "VehicleDriverChanged";

    public const string VehicleDeactivated = "VehicleDeactivated";

    public const string VehicleReactivated = "VehicleReactivated";

    /// <summary>The driver was taken off the vehicle because the driver was deactivated.</summary>
    public const string VehicleDriverRemovedOnDriverDeactivation = "VehicleDriverRemovedOnDriverDeactivation";

    public const string ClientCreated = "ClientCreated";

    public const string ClientUpdated = "ClientUpdated";

    public const string ClientDeactivated = "ClientDeactivated";

    public const string ClientReactivated = "ClientReactivated";

    public const string CityCreated = "CityCreated";
}

public static class AuditEntityTypes
{
    public const string User = "User";

    public const string Driver = "Driver";

    public const string Vehicle = "Vehicle";

    public const string Client = "Client";

    public const string City = "City";
}
