using System.Text.Json.Serialization;

namespace TransportManager.Api.Services.Models;

/// <summary>The filters, search, sort, and page of one driver-list read.</summary>
/// <param name="Search">A substring of the first name, last name, phone number (spaces, slashes,
/// and hyphens ignored), or the assigned vehicle's plate; blank means no search.</param>
public sealed record DriverListQuery(
    int Page = 1,
    DriverStatusFilter Status = DriverStatusFilter.Active,
    DriverAssignmentFilter Assignment = DriverAssignmentFilter.All,
    string? Search = null,
    DriverSort Sort = DriverSort.LastName);

// The converters and member names give the OpenAPI document, and so the generated frontend
// types, the contract's string names instead of numbers. The query binder accepts only these
// names (docs/DESIGN.md, "Vehicle and driver API").
[JsonConverter(typeof(JsonStringEnumConverter<DriverStatusFilter>))]
public enum DriverStatusFilter
{
    [JsonStringEnumMemberName("active")] Active,
    [JsonStringEnumMemberName("inactive")] Inactive,
    [JsonStringEnumMemberName("all")] All
}

[JsonConverter(typeof(JsonStringEnumConverter<DriverAssignmentFilter>))]
public enum DriverAssignmentFilter
{
    [JsonStringEnumMemberName("all")] All,
    [JsonStringEnumMemberName("assigned")] Assigned,
    [JsonStringEnumMemberName("unassigned")] Unassigned
}

[JsonConverter(typeof(JsonStringEnumConverter<DriverSort>))]
public enum DriverSort
{
    [JsonStringEnumMemberName("lastName")] LastName,
    [JsonStringEnumMemberName("firstName")] FirstName,
    [JsonStringEnumMemberName("vehiclePlate")] VehiclePlate
}
