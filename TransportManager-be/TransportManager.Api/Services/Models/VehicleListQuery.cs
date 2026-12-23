using System.Text.Json.Serialization;

namespace TransportManager.Api.Services.Models;

/// <summary>The filters, search, sort, and page of one vehicle-list read.</summary>
/// <param name="OperationalStatus">The only operational status a vehicle must have; null lists every status.</param>
/// <param name="WarningsOnly">Keeps only vehicles with at least one date that is expiring soon or expired on the server's date.</param>
/// <param name="Search">A substring of the plate, make, model, or the current driver's first or last name; blank means no search.</param>
public sealed record VehicleListQuery(
    int Page = 1,
    VehicleStatusFilter Status = VehicleStatusFilter.Active,
    VehicleOperationalStatusFilter? OperationalStatus = null,
    bool WarningsOnly = false,
    string? Search = null,
    VehicleSort Sort = VehicleSort.Plate);

// The converters and member names give the OpenAPI document, and so the generated frontend
// types, the contract's string names instead of numbers. The query binder accepts only these
// names (docs/DESIGN.md, "Vehicle and driver API").
[JsonConverter(typeof(JsonStringEnumConverter<VehicleStatusFilter>))]
public enum VehicleStatusFilter
{
    [JsonStringEnumMemberName("active")] Active,
    [JsonStringEnumMemberName("inactive")] Inactive,
    [JsonStringEnumMemberName("all")] All
}

/// <summary>The declared API names are the codes in <see cref="Domain.VehicleStatusCodes"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<VehicleOperationalStatusFilter>))]
public enum VehicleOperationalStatusFilter
{
    [JsonStringEnumMemberName("AVAILABLE")] Available,
    [JsonStringEnumMemberName("IN_SERVICE")] InService,
    [JsonStringEnumMemberName("ON_TRIP")] OnTrip
}

[JsonConverter(typeof(JsonStringEnumConverter<VehicleSort>))]
public enum VehicleSort
{
    [JsonStringEnumMemberName("plate")] Plate,
    [JsonStringEnumMemberName("makeModel")] MakeModel,
    [JsonStringEnumMemberName("estimatedMileage")] EstimatedMileage,
    [JsonStringEnumMemberName("nearestExpiration")] NearestExpiration
}
