namespace TransportManager.Api.Services.Dtos.Drivers;

/// <summary>The vehicle a driver is currently assigned to.</summary>
/// <param name="Plate">The normalized registration plate, for example <c>BG 253-KL</c>.</param>
public sealed record DriverCurrentVehicleDto(int Id, string Plate);
