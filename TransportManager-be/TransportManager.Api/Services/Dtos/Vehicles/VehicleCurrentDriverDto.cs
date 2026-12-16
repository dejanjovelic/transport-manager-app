namespace TransportManager.Api.Services.Dtos.Vehicles;

/// <summary>The driver currently assigned to a vehicle.</summary>
public sealed record VehicleCurrentDriverDto(int Id, string FirstName, string LastName);
